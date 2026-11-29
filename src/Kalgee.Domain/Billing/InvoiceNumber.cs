using System.Globalization;

namespace Kalgee.Domain.Billing;

/// <summary>Invoice numbers (TS-010 step 3): <c>prefix/yyyy/00001</c>, one series per financial year from April.</summary>
public static class InvoiceNumber
{
    /// <summary>The longest number a GST invoice may carry.</summary>
    public const int MaxLength = 16;

    /// <summary>The financial year of a date as its two short years: May 2026 and March 2027 are both <c>2627</c>.</summary>
    public static string FinancialYear(DateOnly date)
    {
        var start = date.Month >= 4 ? date.Year : date.Year - 1;
        return string.Create(CultureInfo.InvariantCulture, $"{start % 100:00}{(start + 1) % 100:00}");
    }

    public static string Format(string prefix, string financialYear, int sequence)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequence);
        var number = string.Create(CultureInfo.InvariantCulture, $"{prefix}/{financialYear}/{sequence:00000}");
        return number.Length <= MaxLength
            ? number
            : throw new InvalidOperationException($"The invoice number {number} is longer than {MaxLength} characters.");
    }
}
