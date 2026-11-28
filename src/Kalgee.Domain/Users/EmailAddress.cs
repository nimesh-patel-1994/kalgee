namespace Kalgee.Domain.Users;

/// <summary>Login identifier: an email address, trimmed and lower-cased, at most 254 characters (TS-002 step 1).</summary>
public static class EmailAddress
{
    public const int MaxLength = 254;

    /// <summary>Returns the normalised address, or null when the text is not a plausible email address.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

#pragma warning disable CA1308 // TS-002 step 1: email addresses are stored and compared lower-cased
        var email = value.Trim().ToLowerInvariant();
#pragma warning restore CA1308
        var at = email.IndexOf('@', StringComparison.Ordinal);
        var valid = email.Length <= MaxLength
            && at > 0
            && at == email.LastIndexOf('@')
            && email.IndexOf('.', at) > at + 1
            && !email.EndsWith('.')
            && !email.Any(char.IsWhiteSpace);
        return valid ? email : null;
    }
}
