namespace Kalgee.Domain.Billing;

/// <summary>The GST on a taxable value (TS-010 step 2), each tax rounded half-up to two decimals.</summary>
public sealed record TaxSplit(decimal Cgst, decimal Sgst, decimal Igst)
{
    public decimal Total => Cgst + Sgst + Igst;

    /// <param name="taxableValue">The amount before tax.</param>
    /// <param name="ratePercent">The whole GST rate; within a state half of it is CGST and half SGST.</param>
    /// <param name="sameState">Supplier and recipient are registered in the same state.</param>
    public static TaxSplit For(decimal taxableValue, decimal ratePercent, bool sameState)
    {
        if (!sameState)
        {
            return new TaxSplit(0, 0, Tax(taxableValue, ratePercent));
        }

        var half = Tax(taxableValue, ratePercent / 2);
        return new TaxSplit(half, half, 0);
    }

    private static decimal Tax(decimal value, decimal ratePercent) =>
        decimal.Round(value * ratePercent / 100, 2, MidpointRounding.AwayFromZero);
}
