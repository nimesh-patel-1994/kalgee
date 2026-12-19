using Kalgee.Domain.Purchasing;

namespace Kalgee.Domain.Sales;

/// <summary>The buckets of the receivable ageing (OQ-93): the same as the payable ageing, by whole days past the due date. Pure.</summary>
public static class ReceivableAgeing
{
    public static AgeingAmounts Empty => PayableAgeing.Empty;

    /// <param name="openInvoices">Due date and outstanding of each invoice with something left to receive.</param>
    /// <param name="asOf">The day the days past due are counted on.</param>
    /// <param name="unallocatedCredit">Unallocated receipts and credit-note excess of the customer.</param>
    public static AgeingAmounts Build(IEnumerable<(DateOnly DueDate, decimal Outstanding)> openInvoices, DateOnly asOf, decimal unallocatedCredit) =>
        PayableAgeing.Build(openInvoices, asOf, unallocatedCredit);
}
