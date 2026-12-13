using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Purchasing;

public sealed record DocumentLineInput(decimal Quantity, decimal Rate, decimal IgstRate, decimal Discount = 0m);

/// <summary>A line in paise, with the rates as applied to the supply.</summary>
public sealed record DocumentLine(decimal IgstRate, decimal CgstRate, decimal SgstRate, GstSplit Amounts);

public sealed record DocumentSums(IReadOnlyList<DocumentLine> Lines, decimal Subtotal, decimal TaxTotal, decimal GrandTotal);

/// <summary>
/// The money of a purchasing document (TS-025 shared rules): line taxable = quantity × rate − discount rounded to paise, tax per line
/// by <see cref="TaxCalculator"/>, totals are sums of the rounded lines.
/// </summary>
public static class DocumentTotals
{
    public static DocumentSums Calculate(IReadOnlyList<DocumentLineInput> lines, SupplyType supply)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var result = lines.Select(line => Line(line, supply)).ToList();
        var subtotal = result.Sum(l => l.Amounts.TaxableValue);
        var tax = result.Sum(l => l.Amounts.Tax);
        return new DocumentSums(result, subtotal, tax, subtotal + tax);
    }

    private static DocumentLine Line(DocumentLineInput line, SupplyType supply)
    {
        var taxable = Math.Round((line.Quantity * line.Rate) - line.Discount, 2, MidpointRounding.AwayFromZero);
        var split = TaxCalculator.Calculate(taxable, line.IgstRate, inclusive: false, TaxType.Taxable, supply);
        return supply == SupplyType.InterState
            ? new DocumentLine(line.IgstRate, 0, 0, split)
            : new DocumentLine(0, line.IgstRate / 2, line.IgstRate / 2, split);
    }
}
