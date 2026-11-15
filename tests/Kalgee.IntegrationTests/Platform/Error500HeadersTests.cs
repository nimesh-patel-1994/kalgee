using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Development environment: the allowed CORS origin of the admin dev server is configured there.</summary>
public sealed class Error500HeadersTests : ApiTestBase
{
    public Error500HeadersTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task Get_UnexpectedException_Returns500WithSecurityHeadersAndCors()
    {
        using var client = ClientFor(UserA, CompanyA);
        var request = new HttpRequestMessage(HttpMethod.Get, "/v1/test-errors/boom");
        request.Headers.Add("Origin", "http://localhost:5173");

        var response = await client.SendAsync(request);

        Assert.Equal(500, (int)response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("http://localhost:5173", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
