using System.Net;
using System.Text;

using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Review notes carried over from WB-1.1.1.</summary>
public sealed class CarriedOverTests : ApiTestBase
{
    public CarriedOverTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task Post_ChunkedBodyOverOneMegabyte_Returns413()
    {
        using var client = ClientFor(UserA, CompanyA);
        var json = $$"""{"name":"{{new string('a', 1024 * 1024)}}"}""";

        using var response = await SendChunkedAsync(client, json);

        await AssertProblemAsync(response, 413, "payload-too-large");
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task Post_SmallChunkedBodyWithIdempotencyKey_IsAccepted()
    {
        using var client = ClientFor(UserA, CompanyA);

        using var response = await SendChunkedAsync(client, """{"name":"chunked"}""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-004")]
    public async Task ExceptionHandler_ThatItselfFails_StillLogsAndAnswers500()
    {
        await using WebApplicationFactory<Program> broken = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IProblemDetailsService, FailingProblemDetails>()));
        using var client = broken.CreateClient();

        using var response = await client.GetAsync("/v1/test-errors/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(Factory.Logs.Entries, e => e.Contains("The exception handler failed", StringComparison.Ordinal)
            && e.Contains("NotSupportedException", StringComparison.Ordinal)
            && e.Contains("InvalidOperationException", StringComparison.Ordinal)
            && !e.Contains("hunter2", StringComparison.Ordinal));
    }

    private static async Task<HttpResponseMessage> SendChunkedAsync(HttpClient client, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/test-widgets") { Content = new UnsizedContent(Encoding.UTF8.GetBytes(json)) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    /// <summary>A body whose length is not declared, as with chunked transfer.</summary>
    private sealed class UnsizedContent : HttpContent
    {
        private readonly byte[] _body;

        public UnsizedContent(byte[] body)
        {
            _body = body;
            Headers.ContentType = new("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(_body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class FailingProblemDetails : IProblemDetailsService
    {
        public ValueTask WriteAsync(ProblemDetailsContext context) => throw new NotSupportedException();

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context) => throw new NotSupportedException();
    }
}
