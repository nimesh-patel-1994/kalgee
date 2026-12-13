using Kalgee.Domain.Common;

namespace Kalgee.Domain.Files;

/// <summary>
/// An uploaded file (TS-003 step 10). The company id is null for platform files, so this is not <see cref="ITenantOwned"/>; it has
/// the same fail-closed query filter, and the file service writes the company id from the request.
/// </summary>
[AuditName("file")]
public sealed class StoredFile : AuditedEntity
{
    public const string PurposeAvatar = "avatar";
    public const string PurposeCompanyLogo = "company-logo";
    public const string PurposeProductImage = "product-image";
    public const string PurposeLabelDesign = "label-design";
    public const string PurposeDeliveryPhoto = "delivery-photo";
    public const string PurposePurchaseBill = "purchase-bill";

    public Guid? CompanyId { get; init; }

    public required string Purpose { get; init; }

    public required string ContentType { get; init; }

    public required long SizeBytes { get; init; }

#pragma warning disable CA1819 // hash bytes are stored as bytea
    [NotAudited]
    public required byte[] Sha256 { get; init; }
#pragma warning restore CA1819

    [NotAudited]
    public required string StorageKey { get; init; }

    public required string OriginalName { get; init; }

    /// <summary>A product image stored with its two smaller versions beside it (TS-016 step 7).</summary>
    public bool HasRenditions { get; init; }

    /// <summary>A new id, needed before the storage key is built from it.</summary>
    public static Guid NewId() => Guid.CreateVersion7();

    public void UseId(Guid id) => Id = id;
}
