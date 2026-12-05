using Kalgee.Domain.Secrets;

namespace Kalgee.Application.Secrets;

/// <summary>
/// The scopes of the secret store. A company scope is built only from the company of the request (or of the record being
/// deleted), never from a route or body value (SEC-BE-012, BE-REV-025).
/// </summary>
public static class SecretScopes
{
    public const string Platform = SecretValue.PlatformScope;

    private const string CompanyPrefix = "company:";

    public static string Company(Guid companyId) => $"{CompanyPrefix}{companyId:N}";

    /// <summary>The company of a company scope; null for any other scope.</summary>
    public static Guid? CompanyOf(string scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.StartsWith(CompanyPrefix, StringComparison.Ordinal) && Guid.TryParseExact(scope.AsSpan(CompanyPrefix.Length), "N", out var id) ? id : null;
    }
}

/// <summary>Contract schema <c>SecretMask</c>: whether a value is saved and its last characters, never the value.</summary>
public sealed record SecretMaskDto(bool Configured, string? Last4 = null)
{
    /// <param name="saved">The answer of <see cref="ISecretStore.ListAsync"/> for the scope.</param>
    /// <param name="name">The name of the value.</param>
    public static SecretMaskDto Of(IReadOnlyDictionary<string, string?> saved, string name)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return saved.TryGetValue(name, out var last4) ? new SecretMaskDto(true, last4) : new SecretMaskDto(false);
    }
}
