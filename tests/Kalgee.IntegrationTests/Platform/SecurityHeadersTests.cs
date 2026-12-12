using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-010 (verifier-added): every header the security document lists for API responses, not only two of them.</summary>
public sealed class SecurityHeadersTests : ApiTestBase
{
    public SecurityHeadersTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/v1/does-not-exist")]
    [Trait("Scenario", "SEC-010")]
    public async Task Get_Response_CarriesEverySec010Header(string path)
    {
        using var client = ClientFor(null, null);

        var response = await client.GetAsync(path);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("camera=(), microphone=(), geolocation=()", response.Headers.GetValues("Permissions-Policy").Single());
    }

    [Theory]
    [InlineData("/v1/me", true)]
    [InlineData("/v1/me/notification-preferences", true)]
    [InlineData("/v1/auth/does-not-exist", true)]
    [InlineData("/health", false)]
    [Trait("Scenario", "SEC-010")]
    public async Task Get_AuthAndProfileResponses_AreNotCached(string path, bool noStore)
    {
        using var client = ClientFor(null, null);

        var response = await client.GetAsync(path);

        Assert.Equal(noStore, response.Headers.CacheControl?.NoStore ?? false);
    }
}
