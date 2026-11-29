using System.Text.RegularExpressions;

namespace Kalgee.Domain.Tax;

/// <summary>A well-formed, upper-case PAN (TS-005 step 2).</summary>
public sealed partial record Pan
{
    public const int Length = 10;

    private Pan(string value)
    {
        Value = value;
    }

    public string Value { get; }

    /// <summary>The PAN of the trimmed, upper-cased text, or null when the format is wrong.</summary>
    public static Pan? Parse(string? text)
    {
        var value = (text ?? string.Empty).Trim().ToUpperInvariant();
        return Pattern().IsMatch(value) ? new Pan(value) : null;
    }

    /// <summary>The GSTIN carries the PAN of its holder in characters 3 to 12 (OQ-T5).</summary>
    public bool Matches(Gstin gstin)
    {
        ArgumentNullException.ThrowIfNull(gstin);
        return Value == gstin.Pan;
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[A-Z]{5}[0-9]{4}[A-Z]\z")]
    private static partial Regex Pattern();
}
