namespace Kalgee.Domain.Sales;

/// <summary>The rules of a sales invoice that need no data access (TS-030).</summary>
public static class SalesInvoiceRules
{
    public const int MaxLines = 100;

    /// <summary>GST began on this day; no invoice of this system is older.</summary>
    public static readonly DateOnly FirstInvoiceDate = new(2017, 7, 1);


    public const int MaxCharges = 3;

    public const int MaxChargeLabelLength = 40;

    public const int MaxNotesLength = 500;

    public const int MinCancelReasonLength = 3;

    public const int MaxCancelReasonLength = 500;

    public const int MaxAddressLength = 400;

    public const string WalkInName = "Cash customer";

    /// <summary>A sale without a customer record (OQ-78).</summary>
    public static bool AllowsWalkIn(BillType billType) => billType is BillType.Cash or BillType.Retail or BillType.ExhibitionSale;

    /// <summary>Cash and walk-in bills are due the same day, the others after the customer's payment terms (OQ-80).</summary>
    public static DateOnly DueDate(DateOnly invoiceDate, BillType billType, int? paymentTermsDays) =>
        billType == BillType.Cash ? invoiceDate : invoiceDate.AddDays(paymentTermsDays ?? 0);

    /// <summary>Why the invoice may not be cancelled, or null (OQ-69).</summary>
    public static string? CancelRefusal(SalesInvoiceStatus status, DateOnly invoiceDate, DateOnly today)
    {
        if (status != SalesInvoiceStatus.Issued)
        {
            return "The invoice is already cancelled.";
        }

        return invoiceDate == today ? null : "An invoice can be cancelled only on its invoice date. Raise a credit note instead.";
    }
}
