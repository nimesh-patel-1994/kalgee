using System.Text.RegularExpressions;

namespace Kalgee.Domain.Stock;

/// <summary>Limits of stock quantities, costs and holding numbers (TS-017 MS-1.4 steps 2 and 3, OQ-53).</summary>
public static partial class StockRules
{
    public const decimal MaxQuantity = 9_999_999.999m;

    public const decimal MaxUnitCost = 99_999_999.9999m;

    /// <summary>A quantity more than 0, at most <see cref="MaxQuantity"/> and with at most the unit's decimals (0 to 3).</summary>
    public static bool IsValidQuantity(decimal quantity, int unitDecimals) =>
        quantity is > 0 and <= MaxQuantity && HasAtMost(quantity, Math.Clamp(unitDecimals, 0, 3));

    public static bool IsValidUnitCost(decimal cost) => cost is >= 0 and <= MaxUnitCost && HasAtMost(cost, 4);

    public static bool IsValidHoldingNumber(string? number) => number is not null && HoldingNumber().IsMatch(number);

    public static bool HasAtMost(decimal value, int decimals) => decimal.Round(value, decimals) == value;

    /// <summary>The number given to a holding left without one: <c>B-yyMMdd-n</c> for batches, <c>L-yyMMdd-n</c> for lots.</summary>
    public static string AutoNumberPrefix(HoldingKind kind, DateOnly companyDate) =>
        (kind == HoldingKind.Batch ? "B-" : "L-") + companyDate.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture) + "-";

    [GeneratedRegex(@"^[A-Za-z0-9._/-]{1,30}\z")]
    private static partial Regex HoldingNumber();
}
