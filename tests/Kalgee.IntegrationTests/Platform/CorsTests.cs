using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-011: only the configured origin of the admin app gets CORS headers.</summary>
public sealed class CorsTests : ApiTestBase
{
    public CorsTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "SEC-011")]
    [InlineData("GET", "/health")]
    [InlineData("GET", "/v1/me")]
    [InlineData("GET", "/v1/test-errors/boom")]
    [InlineData("OPTIONS", "/v1/me")]
    public async Task Request_FromAForeignOrigin_GetsNoCorsHeaders(string method, string path)
    {
        using var client = ClientFor(UserA, CompanyA);

        var foreign = await SendAsync(client, method, path, "https://evil.example.test");
        var allowed = await SendAsync(client, method, path, "http://localhost:5173");

        Assert.DoesNotContain(foreign.Headers, h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("http://localhost:5173", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, string origin)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("Origin", origin);
        if (method == "OPTIONS")
        {
            request.Headers.Add("Access-Control-Request-Method", "PATCH");
        }

        return client.SendAsync(request);
    }
}
