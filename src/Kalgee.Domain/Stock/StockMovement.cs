using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Stock;

/// <summary>The contract's <c>MovementSource</c>. PH-1 writes opening, stock-in, adjustment and wastage.</summary>
public enum MovementSource
{
    [JsonStringEnumMemberName("opening")]
    Opening,

    [JsonStringEnumMemberName("stock-in")]
    StockIn,

    [JsonStringEnumMemberName("adjustment")]
    Adjustment,

    [JsonStringEnumMemberName("wastage")]
    Wastage,

    [JsonStringEnumMemberName("purchase")]
    Purchase,

    [JsonStringEnumMemberName("sale")]
    Sale,

    [JsonStringEnumMemberName("production")]
    Production,

    [JsonStringEnumMemberName("return")]
    Return,

    [JsonStringEnumMemberName("issue")]
    Issue,
}

/// <summary>
/// One row of the append-only ledger (REQ-024, TS-017): a signed change of one holding and the item's balance after it. Made only by
/// <see cref="StockPosting"/>; it is the record itself, so it is not audited again.
/// </summary>
public sealed class StockMovement : Entity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public Guid StockItemId { get; init; }

    /// <summary>Exactly one of the two holding ids is set.</summary>
    public Guid? InventoryLotId { get; init; }

    public Guid? StockBatchId { get; init; }

    public MovementSource Source { get; init; }

    /// <summary>Signed: + in, - out; never 0.</summary>
    public decimal QtyDelta { get; init; }

    public decimal? UnitCost { get; init; }

    /// <summary>The item's on hand after this movement.</summary>
    public decimal BalanceAfter { get; init; }

    public string? Reason { get; init; }

    public string? SourceType { get; init; }

    public Guid? SourceId { get; init; }

    /// <summary>Server time (REQ-NFR-005).</summary>
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>What a device said, stored as data only (PH-6).</summary>
    public DateTimeOffset? DeviceCreatedAt { get; init; }

    public Guid? CreatedBy { get; init; }

    public Guid HoldingId => InventoryLotId ?? StockBatchId ?? Guid.Empty;

    internal StockMovement()
    {
    }
}
