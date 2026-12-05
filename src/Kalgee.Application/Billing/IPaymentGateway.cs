namespace Kalgee.Application.Billing;

/// <summary>The platform's API keys at the gateway. The secret never appears in text made from this record.</summary>
public sealed record PaymentGatewayKeys(string KeyId, string KeySecret)
{
    public override string ToString() => "***";
}

/// <summary>The online payment provider (TS-022).</summary>
public interface IPaymentGateway
{
    /// <summary>Creates an order for the amount and returns its id.</summary>
    /// <exception cref="Common.Errors.PaymentGatewayException">The gateway failed, refused or did not answer in time.</exception>
    Task<string> CreateOrderAsync(PaymentGatewayKeys keys, long amountPaise, string currency, string receipt, CancellationToken cancellationToken);
}
