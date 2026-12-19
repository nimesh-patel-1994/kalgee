namespace Kalgee.Domain.Sales;

/// <summary>
/// The six-digit HSN rule (REQ-087, OQ-97): built, and asked for by nobody in PH-2. WB-3.4.1 switches it on for the businesses whose
/// turnover needs it. Pure.
/// </summary>
public static class HsnDigitsPolicy
{
    public const int RequiredDigits = 6;

    /// <summary>False only when six digits are required and the code has fewer.</summary>
    public static bool IsAllowed(string? hsnCode, bool requireSixDigits) =>
        !requireSixDigits || (hsnCode?.Count(char.IsAsciiDigit) ?? 0) >= RequiredDigits;
}
