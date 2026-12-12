namespace Kalgee.Domain.StockMasters;

/// <summary>The summary of a price history (TS-018 step 5).</summary>
public static class PriceSummary
{
    /// <summary>The quantity-weighted average, Σ(price × quantity) ÷ Σ quantity, with 4 decimals; null without any quantity.</summary>
    public static decimal? Average(decimal weightedSum, decimal totalQuantity) =>
        totalQuantity > 0 ? decimal.Round(weightedSum / totalQuantity, 4, MidpointRounding.AwayFromZero) : null;
}
