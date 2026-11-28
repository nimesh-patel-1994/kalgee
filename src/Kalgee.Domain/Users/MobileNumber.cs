namespace Kalgee.Domain.Users;

/// <summary>Login identifier: an Indian mobile number stored as E.164, <c>+91</c> plus 10 digits (TS-002 step 1).</summary>
public static class MobileNumber
{
    private const string CountryCode = "+91";

    /// <summary>Returns <c>+91XXXXXXXXXX</c>, or null when the text is not a 10-digit Indian mobile number (optional +91; spaces and hyphens allowed).</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var compact = new string(value.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (compact.StartsWith(CountryCode, StringComparison.Ordinal))
        {
            compact = compact[CountryCode.Length..];
        }

        // Indian mobile numbers have 10 digits and start with 6 to 9.
        var valid = compact.Length == 10 && compact.All(char.IsAsciiDigit) && compact[0] is >= '6' and <= '9';
        return valid ? CountryCode + compact : null;
    }
}
