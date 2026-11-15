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
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement;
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
    public void Prepare_DatabaseMigration_CarriesItsOwnConnectionString()
    {
        foreach (var app in Manifest().GetProperty("apps").EnumerateArray())
        {
            if (!app.TryGetProperty("prepare", out var prepare))
            {
                continue;
            }

            foreach (var command in prepare.EnumerateArray().Select(c => c.GetString()!).Where(c => c.Contains("dotnet ef", StringComparison.Ordinal)))
            {
                Assert.True(
                    command.Contains("ConnectionStrings__Default=", StringComparison.Ordinal),
                    $"'{command}' runs without ConnectionStrings__Default: start.ps1 does not pass the app env to prepare steps, so it falls back to the design-time default and fails to log in.");
            }
        }
    }
}
