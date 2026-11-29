using Kalgee.Domain.Common;

namespace Kalgee.Domain.Billing;

/// <summary>The last number used in a numbered series of one financial year; advanced under its row lock (TS-010 step 3).</summary>
public sealed class DocumentSequence : AuditedEntity
{
    public const string SubscriptionInvoices = "subscription-invoice";

    public string Scope { get; set; } = string.Empty;

    public string FinancialYear { get; set; } = string.Empty;

    public int LastNumber { get; set; }
}
