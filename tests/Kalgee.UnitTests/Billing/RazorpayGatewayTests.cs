using System.Net;
using System.Text;

using Kalgee.Application.Billing;
using Kalgee.Application.Common.Errors;
using Kalgee.Infrastructure.Razorpay;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kalgee.UnitTests.Billing;

/// <summary>The Razorpay client against a stub handler: no network call and only dummy keys (TS-022 step 2, SEC-015).</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class RazorpayGatewayTests
{
    private static readonly PaymentGatewayKeys Keys = new("dummy_key_id", "dummy_key_value"); // secret-scan:ignore (dummy)

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task Create_PostsTheAmountToTheFixedHost_AndReturnsTheOrderId()
    {
        HttpRequestMessage? sent = null;
        var body = string.Empty;
        var gateway = Gateway(async (request, cancellationToken) =>
        {
            sent = request;
            body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return Json(HttpStatusCode.OK, """{"id":"order_dummy1","amount":118000}""");
        });

        var orderId = await gateway.CreateOrderAsync(Keys, 118000, "INR", "KLG/2627/00001", CancellationToken.None);

        Assert.Equal("order_dummy1", orderId);
        Assert.Equal((HttpMethod.Post, new Uri("https://api.razorpay.com/v1/orders")), (sent!.Method, sent.RequestUri));
        Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("dummy_key_id:dummy_key_value")), sent.Headers.Authorization!.Parameter);
        Assert.Equal("""{"amount":118000,"currency":"INR","receipt":"KLG/2627/00001"}""", body.Replace("\\u002F", "/", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Scenario", "BE-T-131")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{}}""")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.Redirect, "")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task Create_ARefusalOrAnUnreadableAnswer_IsAGatewayError(HttpStatusCode status, string answer)
    {
        var gateway = Gateway((_, _) => Task.FromResult(Json(status, answer)));

        await Assert.ThrowsAsync<PaymentGatewayException>(() => gateway.CreateOrderAsync(Keys, 100, "INR", "R-1", CancellationToken.None));
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task Create_ATimeoutOrABrokenConnection_IsAGatewayError_ButACancelledCallerIsNot()
    {
        var slow = Gateway(
            async (_, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
                return Json(HttpStatusCode.OK, "{}");
            },
            TimeSpan.FromMilliseconds(50));
        var broken = Gateway((_, _) => throw new HttpRequestException("no route"));

        await Assert.ThrowsAsync<PaymentGatewayException>(() => slow.CreateOrderAsync(Keys, 100, "INR", "R-1", CancellationToken.None));
        await Assert.ThrowsAsync<PaymentGatewayException>(() => broken.CreateOrderAsync(Keys, 100, "INR", "R-1", CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow.CreateOrderAsync(Keys, 100, "INR", "R-1", cancelled.Token));
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public void NamedClient_HasTheFixedHostAndATimeout_AndKeysNeverPrint()
    {
        var services = new ServiceCollection().AddLogging();
        using var provider = RazorpayGateway.AddRazorpay(services).BuildServiceProvider();

        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(RazorpayGateway.ClientName);

        Assert.Equal((new Uri("https://api.razorpay.com/"), TimeSpan.FromSeconds(10)), (client.BaseAddress, client.Timeout));
        Assert.Equal("***", Keys.ToString());
    }

    [Fact]
    [Trait("Scenario", "SEC-014")]
    public async Task NamedClient_NeverRetriesTheOrderPost()
    {
        var calls = 0;
        var services = new ServiceCollection().AddLogging();
        RazorpayGateway.AddRazorpay(services).AddHttpClient(RazorpayGateway.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new StubHandler((_, _) =>
            {
                calls++;
                return Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, string.Empty));
            }));
        await using var provider = services.BuildServiceProvider();
        var gateway = provider.GetRequiredService<IPaymentGateway>();

        await Assert.ThrowsAsync<PaymentGatewayException>(() => gateway.CreateOrderAsync(Keys, 100, "INR", "R-1", CancellationToken.None));

        Assert.Equal(1, calls);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static RazorpayGateway Gateway(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, TimeSpan? timeout = null) =>
        new(new StubFactory(new StubHandler(answer), timeout ?? TimeSpan.FromSeconds(10)), NullLogger<RazorpayGateway>.Instance);

    private sealed class StubFactory(HttpMessageHandler handler, TimeSpan timeout) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.razorpay.com/"),
            Timeout = timeout,
        };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            answer(request, cancellationToken);
    }
}
