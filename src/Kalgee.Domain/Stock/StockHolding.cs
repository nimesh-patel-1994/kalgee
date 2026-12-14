using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Stock;

/// <summary>Whether a holding may be allocated. PH-2 adds the quality states of batches.</summary>
public enum HoldingStatus
{
    [JsonStringEnumMemberName("available")]
    Available,

    [JsonStringEnumMemberName("blocked")]
    Blocked,
}

/// <summary>
/// What a batch and a lot share (TS-017 data model): a quantity on hand at one unit cost, an optional expiry and the time it came in.
/// <see cref="QtyOnHand"/> is written only by <see cref="StockPosting"/> (SD-106).
/// </summary>
public abstract class StockHolding : AuditedEntity, ITenantOwned
{
    public const int MaxNumberLength = 30;

    private decimal _unitCost;

    public Guid CompanyId { get; set; }

    public Guid StockItemId { get; init; }

    /// <summary>Unique per item (409 <c>holding-number-taken</c>).</summary>
    public required string Number { get; init; }

    public decimal QtyOnHand { get; internal set; }

    public decimal UnitCost { get => _unitCost; init => _unitCost = value; }

    public DateOnly? ExpiryDate { get; init; }

    public DateTimeOffset ReceivedAt { get; init; }

    public HoldingStatus Status { get; set; } = HoldingStatus.Available;

    /// <summary>The document that brought it in, for example <c>opening</c> or <c>stock-adjustment</c>.</summary>
    public string? SourceType { get; init; }

    public Guid? SourceId { get; init; }

    public abstract HoldingKind Kind { get; }

    /// <summary>A purchase bill at another rate settles the cost (TS-027 step 4); movements already written keep theirs.</summary>
    public void Revalue(decimal unitCost) => _unitCost = unitCost;

    /// <summary>The view of this holding that the allocator works on.</summary>
    public FefoHolding ToFefo() => new(Id, QtyOnHand, ExpiryDate, ReceivedAt, Status == HoldingStatus.Available);
}

/// <summary>A lot of raw material, packing or labels (REQ-032): its own number, supplier and price.</summary>
public sealed class InventoryLot : StockHolding
{
    public Guid? SupplierId { get; init; }

    /// <summary>What the lot came in with; set by <see cref="StockPosting"/>.</summary>
    public decimal QtyReceived { get; internal set; }

    public override HoldingKind Kind => HoldingKind.Lot;
}

/// <summary>A batch of a finished good (REQ-032) with its own MRP and selling price (listing §4.21); selling price ≤ MRP.</summary>
public sealed class StockBatch : StockHolding
{
    public DateOnly? ManufacturedOn { get; init; }

    public decimal SellingPrice { get; init; }

    public decimal Mrp { get; init; }

    public override HoldingKind Kind => HoldingKind.Batch;
}
