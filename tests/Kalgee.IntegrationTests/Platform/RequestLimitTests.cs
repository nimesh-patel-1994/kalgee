using System.Net;
using System.Net.Http.Headers;
using System.Text;

using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-014: request size, JSON depth and request time. On real Kestrel: the test server enforces no body limit.</summary>
public sealed class RequestLimitTests : ApiTestBase
{
    public RequestLimitTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory) => factory.UseKestrel(0);

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task Post_JsonBodyOverOneMegabyte_Returns413()
    {
        using var client = ClientFor(null, null);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/forgot")
        {
            Content = Json($$"""{"identifier":"{{new string('a', 1024 * 1024)}}"}"""),
        };
        request.Headers.ExpectContinue = true;

        var response = await client.SendAsync(request);

        await AssertProblemAsync(response, 413, "payload-too-large");
    }

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task Post_UploadOverOneMegabyte_KeepsTheHigherLimitOfTheEndpoint()
    {
        using var client = ClientFor(UserA, CompanyA);
        using var form = new MultipartFormDataContent();
        using var purpose = new StringContent("avatar");
        using var file = new ByteArrayContent(new byte[1536 * 1024]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(purpose, "purpose");
        form.Add(file, "file", "dummy.png");

        var response = await client.PostAsync("/v1/files", form);

        // Read to the end and refused for what it is (zero bytes are no image), not for its size.
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task Post_ImportOverOneMegabyte_KeepsTheHigherLimitOfTheEndpoint()
    {
        using var client = ClientFor(UserA, CompanyA);
        using var form = new MultipartFormDataContent { { new ByteArrayContent(new byte[1536 * 1024]), "file", "data.csv" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/imports/suppliers") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Theory]
    [Trait("Scenario", "SEC-014")]
    [InlineData(31, HttpStatusCode.Accepted)]
    [InlineData(32, HttpStatusCode.BadRequest)]
    public async Task Post_JsonDeeperThan32_Returns400(int arrays, HttpStatusCode expected)
    {
        using var client = ClientFor(null, null);
        var nested = new string('[', arrays) + new string(']', arrays);

        var response = await client.PostAsync("/v1/auth/forgot", Json($$"""{"identifier":"nobody@example.test","extra":{{nested}}}"""));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task Get_RequestRunningPastTheTimeout_IsCancelled()
    {
        var options = Factory.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(30), options.DefaultPolicy!.Timeout);

        // The same pipeline with a short limit and a health check that never ends.
        await using var slow = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<RequestTimeoutOptions>(o => o.DefaultPolicy = new RequestTimeoutPolicy { Timeout = TimeSpan.FromMilliseconds(200) });
            services.AddHealthChecks().AddAsyncCheck("never-ends", async cancellationToken =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return HealthCheckResult.Healthy();
            });
        }));
        using var client = slow.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
