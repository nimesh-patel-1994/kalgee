using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

/// <summary>A line or charge as the tax summary of a printed invoice reads it; <paramref name="Rate"/> is the whole GST rate.</summary>
public sealed record RateSummaryInput(TaxType TaxType, decimal Rate, decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst);

/// <summary>One row of the summary; nil-rated, exempt and zero-rated amounts each have their own row (OQ-84).</summary>
public sealed record RateSummaryRow(TaxType TaxType, decimal Rate, decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst)
{
    public string Label => TaxType switch
    {
        TaxType.NilRated => "Nil-rated",
        TaxType.Exempt => "Exempt",
        TaxType.ZeroRated => "Zero-rated",
        _ => FormattableString.Invariant($"{Rate:0.###}%"),
    };
}

/// <summary>Taxable value and tax per GST rate, from the stored amounts (TS-031 step 2). Pure.</summary>
public static class RateSummary
{
    public static IReadOnlyList<RateSummaryRow> Of(IEnumerable<RateSummaryInput> amounts) =>
    [
        .. amounts
            .GroupBy(a => (a.TaxType, Rate: a.TaxType == TaxType.Taxable ? a.Rate : 0))
            .OrderBy(g => g.Key.TaxType == TaxType.Taxable ? 0 : 1).ThenBy(g => g.Key.Rate).ThenBy(g => g.Key.TaxType)
            .Select(g => new RateSummaryRow(
                g.Key.TaxType, g.Key.Rate, g.Sum(a => a.Taxable), g.Sum(a => a.Cgst), g.Sum(a => a.Sgst), g.Sum(a => a.Igst))),
    ];
}
