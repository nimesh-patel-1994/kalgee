using Kalgee.Domain.Common;

namespace Kalgee.Domain.Secrets;

/// <summary>
/// One encrypted secret (TS-011 step 1). The clear value is never stored; <see cref="Last4"/> is kept beside it so the masked
/// display never decrypts (SEC-BE-012). The audit trail writes the bytes and the last characters as <c>***</c>.
/// </summary>
public sealed class SecretValue : AuditedEntity, IAudited
{
    public const string PlatformScope = "platform";

    public required string Scope { get; init; }

    public required string Name { get; init; }

#pragma warning disable CA1819 // bytea columns
    public byte[] Ciphertext { get; set; } = [];

    public byte[] Nonce { get; set; } = [];

    public byte[] Tag { get; set; } = [];
#pragma warning restore CA1819

    /// <summary>Which master key encrypted the value, for rotation.</summary>
    public int KeyVersion { get; set; }

    /// <summary>The last four characters; null when the value is too short to show any of it.</summary>
    [AuditMasked]
    public string? Last4 { get; set; }
}
