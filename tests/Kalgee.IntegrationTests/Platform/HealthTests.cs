using System.Net;

using Kalgee.Api.RateLimiting;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

public sealed class HealthTests : ApiTestBase
{
    public HealthTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "SEC-013")]
    public async Task Health_MoreThanTheLimitFromOneAddress_Returns429()
    {
        using var client = ClientFor(null, null);
        for (var i = 0; i < AuthRateLimits.HealthPerMinute; i++)
        {
            using var admitted = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, admitted.StatusCode);
        }

        var response = await client.GetAsync("/health");

        await AssertProblemAsync(response, 429, "rate-limited");
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    [Trait("Scenario", "BE-T-009")]
    public async Task Health_DatabaseUp_Returns200Healthy()
    {
        using var client = ClientFor(null, null);

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal("healthy", body.GetProperty("status").GetString());
        Assert.Equal("healthy", body.GetProperty("checks").GetProperty("database").GetString());
        Assert.Equal(Factory.Clock.UtcNow, body.GetProperty("serverTime").GetDateTimeOffset());
    }

    [Fact]
    [Trait("Scenario", "BE-T-009")]
    public async Task Health_DatabaseUnreachable_Returns503Unhealthy()
    {
        // Nothing listens on port 1, which is what a stopped database container looks like to the API.
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=3;Pooling=false", withTestModel: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal("unhealthy", body.GetProperty("status").GetString());
        Assert.Equal("unhealthy", body.GetProperty("checks").GetProperty("database").GetString());
    }
}
