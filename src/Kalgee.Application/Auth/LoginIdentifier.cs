using Kalgee.Domain.Users;

namespace Kalgee.Application.Auth;

/// <summary>The text typed on the login or forgot screen, read as an email address or an Indian mobile number.</summary>
public sealed record LoginIdentifier(string? Email, string? Mobile, string Key, string Masked)
{
    public static LoginIdentifier Parse(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        var email = text.Contains('@', StringComparison.Ordinal) ? EmailAddress.Normalize(text) : null;
        var mobile = email is null ? MobileNumber.Normalize(text) : null;
        var key = email ?? mobile ?? text.ToUpperInvariant();
        return new LoginIdentifier(email, mobile, key, IdentifierMasker.Mask(key));
    }
}

/// <summary>Masks identifiers for logs: <c>a***@d***.com</c>, <c>+91******0000</c> (SEC-006).</summary>
public static class IdentifierMasker
{
    private const string Hidden = "***";

    public static string Mask(string? identifier)
    {
        if (string.IsNullOrEmpty(identifier))
        {
            return Hidden;
        }

        var at = identifier.IndexOf('@', StringComparison.Ordinal);
        if (at > 0 && at < identifier.Length - 1)
        {
            var domain = identifier[(at + 1)..];
            var dot = domain.LastIndexOf('.');
            var suffix = dot > 0 ? domain[dot..] : string.Empty;
            return $"{identifier[0]}{Hidden}@{domain[0]}{Hidden}{suffix}";
        }

        return identifier.StartsWith("+91", StringComparison.Ordinal) && identifier.Length == 13
            ? $"+91******{identifier[^4..]}"
            : Hidden;
    }
}

/// <summary>Password rules beyond length (OQ-T3): 8 to 128 characters, and not the user's own email or mobile number.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    /// <summary>Returns the reason the password is refused, or null when it is acceptable.</summary>
    public static string? Check(string password, string email, string? mobile)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length is < MinLength or > MaxLength)
        {
            return $"The password must have {MinLength} to {MaxLength} characters.";
        }

        var candidate = password.Trim();
        var isOwnIdentifier = string.Equals(candidate, email, StringComparison.OrdinalIgnoreCase)
            || (mobile is not null && (candidate == mobile || MobileNumber.Normalize(candidate) == mobile));
        return isOwnIdentifier ? "The password must not be your own email or mobile number." : null;
    }
}
