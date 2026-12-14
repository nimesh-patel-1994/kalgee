using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Purchasing;

/// <summary>
/// The money of a purchase bill: the lines, then freight and other charges each taxed at its own rate (OQ-61), all by
/// <see cref="DocumentTotals"/>; the round-off matches the paper bill.
/// </summary>
public sealed record BillSums(
    IReadOnlyList<DocumentLine> Lines, DocumentLine Freight, DocumentLine OtherCharges, decimal Subtotal, decimal Cgst, decimal Sgst, decimal Igst, decimal GrandTotal);

public static class BillTotals
{
    public static BillSums Calculate(
        IReadOnlyList<DocumentLineInput> lines, (decimal Amount, decimal IgstRate) freight, (decimal Amount, decimal IgstRate) otherCharges, decimal roundOff, SupplyType supply)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var sums = DocumentTotals.Calculate(
            [.. lines, new DocumentLineInput(1, freight.Amount, freight.IgstRate), new DocumentLineInput(1, otherCharges.Amount, otherCharges.IgstRate)], supply);
        var items = sums.Lines.Take(lines.Count).ToList();
        return new BillSums(
            items,
            sums.Lines[lines.Count],
            sums.Lines[lines.Count + 1],
            items.Sum(l => l.Amounts.TaxableValue),
            sums.Lines.Sum(l => l.Amounts.Cgst),
            sums.Lines.Sum(l => l.Amounts.Sgst),
            sums.Lines.Sum(l => l.Amounts.Igst),
            sums.GrandTotal + roundOff);
    }
}
