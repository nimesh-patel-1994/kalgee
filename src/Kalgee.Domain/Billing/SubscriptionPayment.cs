using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Billing;

/// <summary>How the money came: recorded by the Super Admin, or through Razorpay (BE-065).</summary>
public enum PaymentChannel
{
    Manual,
    Razorpay,
}

public enum PaymentStatus
{
    Created,
    Paid,
    Failed,
    Excess,
}

/// <summary>The contract's methods of a manual payment; the database holds the same spelling.</summary>
public enum ManualPaymentMethod
{
    [JsonStringEnumMemberName("bank-transfer")]
    BankTransfer,

    [JsonStringEnumMemberName("upi")]
    Upi,

    [JsonStringEnumMemberName("cheque")]
    Cheque,

    [JsonStringEnumMemberName("cash")]
    Cash,

    [JsonStringEnumMemberName("other")]
    Other,
}

public static class PaymentMethodText
{
    /// <summary>The spelling of the contract and the database.</summary>
    public static string Of(ManualPaymentMethod method) => method switch
    {
        ManualPaymentMethod.BankTransfer => "bank-transfer",
        ManualPaymentMethod.Upi => "upi",
        ManualPaymentMethod.Cheque => "cheque",
        ManualPaymentMethod.Cash => "cash",
        ManualPaymentMethod.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };
}

/// <summary>
/// A payment of a subscription invoice (TS-010 step 6). Not <see cref="ITenantOwned"/>: the Super Admin and the webhook write it
/// without a tenant context; it has the same fail-closed query filter.
/// </summary>
public sealed class SubscriptionPayment : AuditedEntity, IAudited
{
    public Guid CompanyId { get; set; }

    public Guid InvoiceId { get; set; }

    public PaymentChannel Channel { get; set; }

    public PaymentStatus Status { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Of a manual payment only.</summary>
    public ManualPaymentMethod? ManualMethod { get; set; }

    public string? Reference { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    /// <summary>Of an online payment: the order the checkout pays.</summary>
    public string? RazorpayOrderId { get; set; }

    /// <summary>Of an online payment: the payment the gateway captured.</summary>
    public string? RazorpayPaymentId { get; set; }
}
