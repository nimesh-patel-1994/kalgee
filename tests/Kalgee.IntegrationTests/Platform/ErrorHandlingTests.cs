using System.Net.Http.Json;
using System.Text;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Runs in the Production environment: error responses must never carry internals.</summary>
public sealed class ErrorHandlingTests : ApiTestBase
{
    public ErrorHandlingTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override string Environment => "Production";

    [Fact]
    [Trait("Scenario", "BE-T-010")]
    public async Task Get_UnexpectedException_Returns500ProblemWithoutInternals()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.GetAsync("/v1/test-errors/boom");

        await AssertProblemAsync(response, 500, "internal-error");
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-internal-detail", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task Get_UnexpectedException_Production_LogsTypeAndTraceIdButNotTheMessage()
    {
        using var client = ClientFor(UserA, CompanyA);

        await client.GetAsync("/v1/test-errors/boom");

        var logged = string.Join('\n', Factory.Logs.Entries);
        Assert.Contains("InvalidOperationException", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-internal-detail", logged, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-011")]
    public async Task Post_InvalidBody_Returns400ValidationFailedWithFieldErrors()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.PostAsJsonAsync("/v1/test-widgets", new { name = string.Empty });

        await AssertProblemAsync(response, 400, "validation-failed");
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.NotEmpty(errors.GetProperty("name").EnumerateArray());
    }

    [Fact]
    [Trait("Scenario", "BE-T-011")]
    public async Task Post_MalformedJson_Returns400MalformedRequest()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.PostAsync("/v1/test-widgets", new StringContent("{ not json", Encoding.UTF8, "application/json"));

        await AssertProblemAsync(response, 400, "malformed-request");
    }

    [Fact]
    [Trait("Scenario", "BE-T-011")]
    public async Task Get_UnknownRoute_Returns404Problem()
    {
        using var client = ClientFor(UserA, CompanyA);

        await AssertProblemAsync(await client.GetAsync("/v1/does-not-exist"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-011")]
    public async Task Patch_UnknownId_Returns404NotFoundProblem()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.PatchAsJsonAsync($"/v1/test-widgets/{Guid.NewGuid()}", new { name = "x", version = 1 });

        await AssertProblemAsync(response, 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task Get_AnyResponse_CarriesSecurityHeaders()
    {
        using var client = ClientFor(null, null);

        var response = await client.GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}
