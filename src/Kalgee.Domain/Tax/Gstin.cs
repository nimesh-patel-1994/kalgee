using System.Text.RegularExpressions;

namespace Kalgee.Domain.Tax;

/// <summary>Why a text is not a GSTIN.</summary>
public enum GstinError
{
    None,
    Format,
    StateCode,
    CheckCharacter,
}

/// <summary>
/// A valid, upper-case GSTIN (TS-005 step 2): format, a known state code in characters 1 and 2, the PAN in characters 3 to 12
/// and the mod-36 check character at the end.
/// </summary>
public sealed partial record Gstin
{
    public const int Length = 15;

    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    private Gstin(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public string StateCode => Value[..2];

    public string Pan => Value.Substring(2, Tax.Pan.Length);

    /// <summary>The GSTIN of the trimmed, upper-cased text, or null with the first rule it breaks in <paramref name="error"/>.</summary>
    public static Gstin? Parse(string? text, out GstinError error)
    {
        var value = (text ?? string.Empty).Trim().ToUpperInvariant();
        if (!Pattern().IsMatch(value))
        {
            error = GstinError.Format;
        }
        else if (!GstStates.Exists(value[..2]))
        {
            error = GstinError.StateCode;
        }
        else if (CheckCharacter(value.AsSpan(0, Length - 1)) != value[Length - 1])
        {
            error = GstinError.CheckCharacter;
        }
        else
        {
            error = GstinError.None;
            return new Gstin(value);
        }

        return null;
    }

    /// <summary>
    /// The check character of the first 14 characters (digits and capitals only): factors 1 and 2 alternate from the left, the
    /// quotient and remainder of each product by 36 are added, and the check value brings the sum to a multiple of 36.
    /// </summary>
    public static char CheckCharacter(ReadOnlySpan<char> first14)
    {
        var sum = 0;
        for (var i = 0; i < first14.Length; i++)
        {
            var product = Alphabet.IndexOf(first14[i], StringComparison.Ordinal) * (1 + (i % 2));
            sum += (product / Alphabet.Length) + (product % Alphabet.Length);
        }

        return Alphabet[(Alphabet.Length - (sum % Alphabet.Length)) % Alphabet.Length];
    }

    public override string ToString() => Value;

    // \z rather than $, which would accept a final line break.
    [GeneratedRegex(@"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]\z")]
    private static partial Regex Pattern();
}
