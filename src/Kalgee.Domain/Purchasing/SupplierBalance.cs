namespace Kalgee.Domain.Purchasing;

/// <summary>
/// What is owed to a supplier (TS-028 step 4). Pure: the caller adds up the documents. A bill is settled by allocations and debit
/// notes; what they take beyond its total is the supplier's credit, not a negative bill.
/// </summary>
public static class SupplierBalance
{
    /// <summary>Total less allocations and debit notes, never below 0.</summary>
    public static decimal BillOutstanding(decimal total, decimal allocated, decimal debitNotes) => Math.Max(0m, total - allocated - debitNotes);

    /// <summary>What allocations and debit notes took beyond the bill's total (a debit note on a paid bill).</summary>
    public static decimal BillExcess(decimal total, decimal allocated, decimal debitNotes) => Math.Max(0m, allocated + debitNotes - total);

    /// <summary>Σ bills − Σ payments − Σ debit notes; positive is payable to the supplier, negative is credit.</summary>
    public static decimal Payable(decimal bills, decimal payments, decimal debitNotes) => bills - payments - debitNotes;
}
