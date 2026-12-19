namespace Kalgee.Domain.Sales;

/// <summary>
/// What a customer owes (TS-032 step 4). Pure: the caller adds up the documents. An invoice is settled by allocations and credit
/// notes; what they take beyond its total is the customer's credit, not a negative invoice.
/// </summary>
public static class CustomerBalance
{
    /// <summary>Total less allocations and credit notes, never below 0.</summary>
    public static decimal InvoiceOutstanding(decimal total, decimal allocated, decimal creditNotes) => Math.Max(0m, total - allocated - creditNotes);

    /// <summary>What allocations and credit notes took beyond the invoice's total (a credit note on a paid invoice).</summary>
    public static decimal InvoiceExcess(decimal total, decimal allocated, decimal creditNotes) => Math.Max(0m, allocated + creditNotes - total);

    /// <summary>Σ invoices − Σ receipts − Σ credit notes; positive is receivable from the customer, negative is credit.</summary>
    public static decimal Receivable(decimal invoices, decimal receipts, decimal creditNotes) => invoices - receipts - creditNotes;
}
