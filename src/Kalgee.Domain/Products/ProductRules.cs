using System.Text.RegularExpressions;

namespace Kalgee.Domain.Products;

/// <summary>The format rules of the product fields (TS-016 steps 1 and 3), the same in the request check and in the database.</summary>
public static partial class ProductRules
{
    /// <summary>The HSN pattern, which is also the CHECK constraint of the table.</summary>
    public const string HsnPatternSql = "^[0-9]{4,8}$";

    public static bool IsValidSku(string? sku) => sku is not null && SkuPattern().IsMatch(sku);

    /// <summary>HSN code of 4 to 8 digits, checked by format and not against the seeded headings (OQ-31).</summary>
    public static bool IsValidHsn(string? hsn) => hsn is not null && HsnPattern().IsMatch(hsn);

    // \z, not $: $ also matches before a trailing newline.
    [GeneratedRegex("^[A-Za-z0-9._/-]{1,40}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex SkuPattern();

    [GeneratedRegex("^[0-9]{4,8}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex HsnPattern();
}
