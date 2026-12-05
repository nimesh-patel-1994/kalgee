using System.Collections.Concurrent;

using Kalgee.Application.Billing;
using Kalgee.Application.Common.Errors;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>The payment gateway of the tests: numbers its orders and can fail as the real client does.</summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private int _orders;

    public ConcurrentQueue<(PaymentGatewayKeys Keys, long AmountPaise, string Currency, string Receipt)> Calls { get; } = new();

    /// <summary>While set, every call fails like a timeout or a refusal.</summary>
    public bool Fails { get; set; }

    public async Task<string> CreateOrderAsync(
        PaymentGatewayKeys keys, long amountPaise, string currency, string receipt, CancellationToken cancellationToken)
    {
        Calls.Enqueue((keys, amountPaise, currency, receipt));
        // Long enough for parallel requests to meet here.
        await Task.Delay(50, cancellationToken);
        return Fails
            ? throw new PaymentGatewayException("The payment gateway did not create the order. Try again.")
            : $"order_test{Interlocked.Increment(ref _orders):D4}";
    }
}
