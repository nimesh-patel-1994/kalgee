namespace Kalgee.Application.Common;

internal static class Text
{
    /// <summary>The trimmed text, or null when there is nothing in it.</summary>
    public static string? TrimToNull(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
