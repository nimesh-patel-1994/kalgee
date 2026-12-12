using System.Text;

using Kalgee.Application.Auth;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-001: no token signing key in the repository; only Development makes its own. No database is needed.</summary>
public sealed class SigningKeyTests
{
    private const string Server = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=3;Pooling=false";

    [Fact]
    [Trait("Scenario", "SEC-001")]
    public async Task Start_InDevelopmentWithoutAKey_MakesARandomOnePerRun()
    {
        await using var first = WithoutKey("Development");
        await using var second = WithoutKey("Development");

        var key = KeyOf(first);

        Assert.True(Encoding.UTF8.GetByteCount(key) >= AuthOptions.MinSigningKeyBytes);
        Assert.NotEqual(key, KeyOf(second));
    }

    [Fact]
    [Trait("Scenario", "SEC-001")]
    public async Task Start_OutsideDevelopmentWithoutAKey_Refuses()
    {
        await using var factory = WithoutKey("Production");

        var refusal = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("Auth:SigningKey", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "SEC-001")]
    public void DevelopmentSettingsFile_HoldsNoSigningKey()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        var settings = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Kalgee.Api", "appsettings.Development.json"));

        Assert.DoesNotContain("\"SigningKey\"", settings, StringComparison.Ordinal);
    }

    private static ApiFactory WithoutKey(string environment)
    {
        var factory = new ApiFactory(Server, environment, withTestModel: false);
        factory.Settings["Auth:SigningKey"] = string.Empty;
        return factory;
    }

    private static string KeyOf(ApiFactory factory) => factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.SigningKey;
}
