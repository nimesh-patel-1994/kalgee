using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>How a share link was meant to reach the buyer (TS-031 steps 6 and 7).</summary>
public enum ShareChannel
{
    [JsonStringEnumMemberName("link")]
    Link,

    [JsonStringEnumMemberName("whatsapp")]
    Whatsapp,

    [JsonStringEnumMemberName("sms")]
    Sms,

    [JsonStringEnumMemberName("email")]
    Email,
}

/// <summary>
/// A link that opens one invoice PDF without sign-in (TS-031 step 8, SEC-BE-028). Only the SHA-256 of the token is kept.
/// </summary>
public sealed class InvoiceShareLink : AuditedEntity, ITenantOwned
{
    public const int DefaultDays = 30;

    public const int MaxDays = 30;

    public const int MaxRecipientLength = 60;

    public InvoiceShareLink()
    {
    }

    /// <summary>A link made with an Idempotency-Key has an id derived from it, so a retry finds it.</summary>
    public InvoiceShareLink(Guid id) => Id = id;

    public Guid CompanyId { get; set; }

    public Guid SalesInvoiceId { get; init; }

    [NotAudited]
#pragma warning disable CA1819 // bytea column
    public required byte[] TokenHash { get; set; }
#pragma warning restore CA1819

    public ShareChannel Channel { get; init; }

    /// <summary>The masked mobile number or email address.</summary>
    public string? RecipientMasked { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; private set; }

    [NotAudited]
    public int OpenCount { get; private set; }

    [NotAudited]
    public DateTimeOffset? LastOpenedAt { get; private set; }

    /// <summary>A repeat keeps the first time.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
