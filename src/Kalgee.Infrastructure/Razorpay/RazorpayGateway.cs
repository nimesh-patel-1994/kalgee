using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Billing;
using Kalgee.Application.Common.Errors;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;

using Polly;

namespace Kalgee.Infrastructure.Razorpay;

/// <summary>
/// The Razorpay Orders API over one named <see cref="HttpClient"/> with a fixed host and a timeout (TS-022 step 2, SEC-015).
/// Nothing of a request or response is logged except the status. No retry of the order POST: a second request would open a second order.
/// </summary>
public sealed partial class RazorpayGateway : IPaymentGateway
{
    public const string ClientName = "razorpay";

    private const int MaxOrderIdLength = 100;

    private static readonly Uri Host = new("https://api.razorpay.com/");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IHttpClientFactory _clients;
    private readonly ILogger<RazorpayGateway> _logger;

    public RazorpayGateway(IHttpClientFactory clients, ILogger<RazorpayGateway> logger)
    {
        _clients = clients;
        _logger = logger;
    }

    public static IServiceCollection AddRazorpay(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var builder = services.AddHttpClient(ClientName, client =>
            {
                client.BaseAddress = Host;
                client.MaxResponseContentBufferSize = 64 * 1024;
            })
            // A redirect would leave the fixed host.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        // Timeouts and a circuit breaker (SEC-014). NEVER retry the payment POSTs: they are not idempotent, so only safe
        // methods (GET and the like) are retried.
        builder.AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());
        // Set after the resilience handler, which removes the client's own timeout.
        builder.ConfigureHttpClient(client => client.Timeout = Timeout);
        return services.AddSingleton<IPaymentGateway, RazorpayGateway>();
    }

    public async Task<string> CreateOrderAsync(
        PaymentGatewayKeys keys, long amountPaise, string currency, string receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        using var client = _clients.CreateClient(ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("v1/orders", UriKind.Relative))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { amount = amountPaise, currency, receipt }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keys.KeyId}:{keys.KeySecret}")));
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogRefused((int)response.StatusCode);
                throw Failed();
            }

            var order = await response.Content.ReadFromJsonAsync<Order>(cancellationToken);
            if (order?.Id is { Length: > 0 and <= MaxOrderIdLength } id)
            {
                return id;
            }

            LogRefused((int)response.StatusCode);
            throw Failed();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or FormatException or ExecutionRejectedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // ExecutionRejectedException: the resilience handler's timeout or open circuit. The last case is the timeout of the client.
            LogUnreachable(ex.GetType().Name);
            throw Failed();
        }
    }

    private static PaymentGatewayException Failed() => new("The payment gateway did not create the order. Try again.");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay did not create an order: HTTP {Status}")]
    private partial void LogRefused(int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay order request failed: {ExceptionType}")]
    private partial void LogUnreachable(string exceptionType);

    private sealed record Order(string? Id);
}
