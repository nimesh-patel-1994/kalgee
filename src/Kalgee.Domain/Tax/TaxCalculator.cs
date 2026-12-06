namespace Kalgee.Domain.Tax;

/// <summary>
/// The GST of an amount (TS-014 step 4). Money is rounded to 2 decimals, half away from zero. Intra-state tax is labelled SGST
/// in PH-1, union territories included (OQ-35).
/// </summary>
public static class TaxCalculator
{
    /// <param name="amount">The price: with the tax in it when <paramref name="inclusive"/>, otherwise before tax.</param>
    /// <param name="ratePercent">The whole rate, which between states is the IGST rate.</param>
    public static GstSplit Calculate(decimal amount, decimal ratePercent, bool inclusive, TaxType taxType, SupplyType supply)
    {
        if (taxType != TaxType.Taxable)
        {
            return new GstSplit(amount, 0, 0, 0);
        }

        var taxable = inclusive ? Round(amount * 100 / (100 + ratePercent)) : amount;
        var tax = inclusive ? amount - taxable : Round(taxable * ratePercent / 100);
        if (supply == SupplyType.InterState)
        {
            return new GstSplit(taxable, 0, 0, tax);
        }

        // An odd paisa goes to CGST, so the two halves always add up to the tax.
        var cgst = Round(tax / 2);
        return new GstSplit(taxable, cgst, tax - cgst, 0);
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
