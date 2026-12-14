namespace Kalgee.Domain.Purchasing;

/// <summary>Unit costs that a purchase bill settles (TS-027 steps 2 and 4), 4 decimals, half away from zero.</summary>
public static class BillCostRule
{
    /// <summary>The rate after discount.</summary>
    public static decimal NetRate(decimal taxable, decimal quantity) => Round(taxable / quantity);

    /// <summary>
    /// The cost of a received lot or batch: what is billed at the bill rates, the rest at the purchase order rate. All billed at one
    /// rate gives exactly that rate.
    /// </summary>
    /// <param name="received">The quantity of the receipt line.</param>
    /// <param name="poRate">The rate it was received at.</param>
    /// <param name="billed">Every bill line of the receipt line so far.</param>
    public static decimal LotCost(decimal received, decimal poRate, IEnumerable<(decimal Quantity, decimal NetRate)> billed)
    {
        ArgumentNullException.ThrowIfNull(billed);
        var quantity = 0m;
        var value = 0m;
        foreach (var line in billed)
        {
            quantity += line.Quantity;
            value += line.Quantity * line.NetRate;
        }

        return Round((value + ((received - quantity) * poRate)) / received);
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
