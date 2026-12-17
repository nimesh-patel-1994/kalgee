using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

/// <summary>The price per unit with GST, before discount, may not be above the batch MRP (OQ-73).</summary>
public static class MrpRule
{
    /// <param name="rate">The price per unit: with the tax in it when <paramref name="pricesIncludeTax"/>.</param>
    /// <param name="igstRate">The whole rate of the product.</param>
    /// <param name="taxType">Only taxable products add tax to the rate.</param>
    /// <param name="pricesIncludeTax">The company setting stored on the invoice.</param>
    /// <param name="mrp">The MRP of the batch.</param>
    public static bool IsAllowed(decimal rate, decimal igstRate, TaxType taxType, bool pricesIncludeTax, decimal mrp)
    {
        var withTax = pricesIncludeTax || taxType != TaxType.Taxable
            ? rate
            : Math.Round(rate * (100 + igstRate) / 100, 2, MidpointRounding.AwayFromZero);
        return withTax <= mrp;
    }
}
