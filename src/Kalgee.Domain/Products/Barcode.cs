namespace Kalgee.Domain.Products;

/// <summary>Barcode text rules (TS-016 step 1, OQ-43): printable ASCII, and a GS1 check digit for the all-digit lengths that carry one.</summary>
public static class Barcode
{
    /// <summary>Printable ASCII, space excluded.</summary>
    public static bool IsPrintableAscii(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 0 && value.All(c => c is > ' ' and <= '~');
    }

    /// <summary>All digits of 8, 12, 13 or 14: such a barcode is a GS1 number (EAN-8, UPC-A, EAN-13, GTIN-14).</summary>
    public static bool IsGs1Length(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length is 8 or 12 or 13 or 14 && value.All(char.IsAsciiDigit);
    }

    /// <summary>The last digit is the check digit of the others: weights 3, 1, 3, ... from the digit next to it.</summary>
    public static bool HasValidCheckDigit(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        var sum = 0;
        for (var i = digits.Length - 2; i >= 0; i--)
        {
            sum += (digits[i] - '0') * ((digits.Length - 2 - i) % 2 == 0 ? 3 : 1);
        }

        return (10 - (sum % 10)) % 10 == digits[^1] - '0';
    }
}
