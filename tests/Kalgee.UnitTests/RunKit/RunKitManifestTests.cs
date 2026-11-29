using System.Text.Json;

namespace Kalgee.UnitTests.RunKit;

/// <summary>
/// BE-T-020 (static part, verifier-added): what start.cmd would do is checked from <c>run/run.json</c> without starting anything.
/// run/start.ps1 applies an app's <c>env</c> only to its <c>start</c> command, so a <c>prepare</c> step that needs the database must
/// carry its own connection string.
/// </summary>
public sealed class RunKitManifestTests
{
    private static JsonElement Manifest()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        var path = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Kalgee.sln not found."), "run", "run.json");
        return JsonElement.Parse(File.ReadAllText(path));
    }

    [Fact]
    [Trait("Scenario", "BE-T-020")]
    public void Apps_ListApiOnPort5000AndAdminOnPort5173WithHealthUrls()
    {
        var apps = Manifest().GetProperty("apps").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!);

        Assert.Equal("http://localhost:5000/health", apps["api"].GetProperty("health").GetString());
        Assert.Equal("http://localhost:5173/", apps["admin"].GetProperty("health").GetString());
        Assert.All(apps.Values, a => Assert.True(a.GetProperty("health_timeout_sec").GetInt32() <= 120));
    }

    [Fact]
    [Trait("Scenario", "BE-T-020")]
    public void Api_EveryStart_AppliesMigrationsWithItsConnectionString()
    {
        var api = Manifest().GetProperty("apps").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "api");
        var start = api.GetProperty("start").GetString()!;

        // start.ps1 runs prepare only on the first run, so the migration belongs to the start command (WB-1.1.2 finding F-1).
        // The roles come first (BE-064): the migration grants to them.
        Assert.StartsWith("docker compose -f docker-compose.dev.yml run --rm -T db-roles && dotnet ef database update ", start, StringComparison.Ordinal);
        Assert.Contains("&& dotnet run ", start, StringComparison.Ordinal);

        // start.ps1 passes the app env to the start command: migrations as the owner, the API as the application role.
        var env = api.GetProperty("env");
        Assert.EndsWith("Username=kalgee_app", env.GetProperty("ConnectionStrings__Default").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("Username=kalgee", env.GetProperty("ConnectionStrings__Migrations").GetString(), StringComparison.Ordinal);
    }
}
