using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

public sealed record SalesLineInput(decimal Quantity, decimal Rate, decimal Discount, decimal IgstRate, TaxType TaxType);

/// <summary>Another charge: an amount before tax at its own rate (OQ-82).</summary>
public sealed record SalesChargeInput(decimal Amount, decimal IgstRate);

/// <summary>A line or charge in paise, with the rates as applied to the supply.</summary>
public sealed record SalesAmount(decimal IgstRate, decimal CgstRate, decimal SgstRate, GstSplit Amounts)
{
    public decimal Total => Amounts.TaxableValue + Amounts.Tax;
}

/// <param name="Lines">In the order of the input lines.</param>
/// <param name="Charges">In the order of the input charges.</param>
/// <param name="TaxableTotal">The lines only; the charges are beside it.</param>
/// <param name="ChargesTotal">The charges before tax.</param>
/// <param name="Cgst">Of lines and charges together; so are <paramref name="Sgst"/> and <paramref name="Igst"/>.</param>
/// <param name="Sgst">State tax.</param>
/// <param name="Igst">Tax between states.</param>
/// <param name="RoundOff">What makes the total a whole rupee, −0.50 to 0.50 (OQ-83).</param>
/// <param name="GrandTotal">Whole rupees.</param>
public sealed record SalesSums(
    IReadOnlyList<SalesAmount> Lines,
    IReadOnlyList<SalesAmount> Charges,
    decimal TaxableTotal,
    decimal ChargesTotal,
    decimal Cgst,
    decimal Sgst,
    decimal Igst,
    decimal RoundOff,
    decimal GrandTotal);

/// <summary>The money of a sales invoice (TS-030 shared rules): every tax through <see cref="TaxCalculator"/>, totals of rounded lines.</summary>
public static class SalesTotals
{
    /// <summary>Quantity × rate in paise, the most a discount may be.</summary>
    public static decimal Gross(decimal quantity, decimal rate) => Round(quantity * rate);

    public static SalesSums Calculate(
        IReadOnlyList<SalesLineInput> lines, IReadOnlyList<SalesChargeInput> charges, bool pricesIncludeTax, SupplyType supply)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(charges);
        var lineAmounts = lines
            .Select(l => Amount(Gross(l.Quantity, l.Rate) - l.Discount, l.IgstRate, pricesIncludeTax, l.TaxType, supply))
            .ToList();
        var chargeAmounts = charges.Select(c => Amount(c.Amount, c.IgstRate, false, TaxType.Taxable, supply)).ToList();
        var all = lineAmounts.Concat(chargeAmounts).ToList();
        var taxable = lineAmounts.Sum(a => a.Amounts.TaxableValue);
        var chargesTotal = chargeAmounts.Sum(a => a.Amounts.TaxableValue);
        var cgst = all.Sum(a => a.Amounts.Cgst);
        var sgst = all.Sum(a => a.Amounts.Sgst);
        var igst = all.Sum(a => a.Amounts.Igst);
        var beforeRounding = taxable + chargesTotal + cgst + sgst + igst;
        var grandTotal = Math.Round(beforeRounding, 0, MidpointRounding.AwayFromZero);
        return new SalesSums(lineAmounts, chargeAmounts, taxable, chargesTotal, cgst, sgst, igst, grandTotal - beforeRounding, grandTotal);
    }

    /// <summary>
    /// A discount shared over the parts of a split line in proportion to their gross: the running total is rounded, so each part
    /// stays within its own gross and the shares add up to the discount.
    /// </summary>
    public static IReadOnlyList<decimal> SplitDiscount(decimal discount, IReadOnlyList<decimal> grossAmounts)
    {
        ArgumentNullException.ThrowIfNull(grossAmounts);
        var total = grossAmounts.Sum();
        var shares = new List<decimal>(grossAmounts.Count);
        var running = 0m;
        var given = 0m;
        foreach (var gross in grossAmounts)
        {
            running += gross;
            var upTo = total == 0 ? 0 : Round(discount * running / total);
            shares.Add(upTo - given);
            given = upTo;
        }

        return shares;
    }

    private static SalesAmount Amount(decimal amount, decimal igstRate, bool inclusive, TaxType taxType, SupplyType supply)
    {
        var split = TaxCalculator.Calculate(amount, igstRate, inclusive, taxType, supply);
        if (taxType != TaxType.Taxable)
        {
            return new SalesAmount(0, 0, 0, split);
        }

        return supply == SupplyType.InterState
            ? new SalesAmount(igstRate, 0, 0, split)
            : new SalesAmount(0, igstRate / 2, igstRate / 2, split);
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
