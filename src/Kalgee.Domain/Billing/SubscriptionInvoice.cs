using Kalgee.Domain.Common;

namespace Kalgee.Domain.Billing;

public enum InvoiceStatus
{
    Issued,
    Paid,
}

/// <summary>The supplier or the recipient as the invoice shows it.</summary>
public sealed record InvoiceParty(string Name, string Gstin, string Address);

/// <summary>
/// The GST invoice of one subscription period (TS-010). Everything on it is a copy taken when it was issued and is never
/// recalculated. Not <see cref="ITenantOwned"/>: the Super Admin and the jobs write it without a tenant context; it has the same
/// fail-closed query filter.
/// </summary>
public sealed class SubscriptionInvoice : AuditedEntity, IAudited
{
    // For EF Core.
    private SubscriptionInvoice()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid SubscriptionId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public string FinancialYear { get; private set; } = string.Empty;

    public DateOnly IssueDate { get; private set; }

    public DateOnly PeriodStart { get; private set; }

    public DateOnly PeriodEnd { get; private set; }

    public InvoiceParty Supplier { get; private set; } = null!;

    public InvoiceParty Recipient { get; private set; } = null!;

    /// <summary>The recipient's GST state code.</summary>
    public string PlaceOfSupply { get; private set; } = string.Empty;

    public string Sac { get; private set; } = string.Empty;

    public decimal TaxRate { get; private set; }

    public decimal TaxableValue { get; private set; }

    public decimal Cgst { get; private set; }

    public decimal Sgst { get; private set; }

    public decimal Igst { get; private set; }

    public decimal Total { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>The only change an issued invoice allows (TS-010 step 6).</summary>
    public void MarkPaid(DateTimeOffset paidAt)
    {
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvalidOperationException($"Invoice {Number} is already paid.");
        }

        Status = InvoiceStatus.Paid;
        PaidAt = paidAt;
    }

    /// <summary>The first two characters of both GSTINs decide between CGST with SGST and IGST.</summary>
    public static SubscriptionInvoice Issue(
        Guid companyId, Guid subscriptionId, string number, DateOnly issueDate, DateOnly periodStart, DateOnly periodEnd,
        InvoiceParty supplier, InvoiceParty recipient, string sac, decimal taxRate, decimal taxableValue)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(recipient);
        var placeOfSupply = recipient.Gstin[..2];
        var tax = TaxSplit.For(taxableValue, taxRate, supplier.Gstin[..2] == placeOfSupply);
        return new SubscriptionInvoice
        {
            CompanyId = companyId,
            SubscriptionId = subscriptionId,
            Number = number,
            FinancialYear = InvoiceNumber.FinancialYear(issueDate),
            IssueDate = issueDate,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Supplier = supplier,
            Recipient = recipient,
            PlaceOfSupply = placeOfSupply,
            Sac = sac,
            TaxRate = taxRate,
            TaxableValue = taxableValue,
            Cgst = tax.Cgst,
            Sgst = tax.Sgst,
            Igst = tax.Igst,
            Total = taxableValue + tax.Total,
            Status = InvoiceStatus.Issued,
        };
    }
}
