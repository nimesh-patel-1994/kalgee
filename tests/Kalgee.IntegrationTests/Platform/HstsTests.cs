using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Mvc.Testing;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-002: in Production an HTTPS response carries HSTS (the middleware skips plain http and loopback hosts by design).</summary>
public sealed class HstsTests : ApiTestBase
{
    public HstsTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override string Environment => "Production";

    [Fact]
    [Trait("Scenario", "SEC-002")]
    public async Task Get_HttpsRequestInProduction_CarriesStrictTransportSecurity()
    {
        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.kalgee.test") });

        var response = await client.GetAsync("/health");

        var value = response.Headers.GetValues("Strict-Transport-Security").Single();
        Assert.Contains("max-age=31536000", value, StringComparison.Ordinal);
    }
}
