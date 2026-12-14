using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>Goods received against a purchase order (REQ-079, TS-026). Saved once; only photos are added later.</summary>
public sealed class GoodsReceipt : AuditedEntity, ITenantOwned
{
    public const int MaxChallanLength = 40;

    public const int MaxNotesLength = 1000;

    public const int MaxLines = 50;

    public const int MaxPhotos = 10;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid PurchaseOrderId { get; init; }

    public Guid SupplierId { get; init; }

    public DateOnly ReceivedOn { get; init; }

    public string? ChallanNumber { get; init; }

    public string? Notes { get; init; }
}
