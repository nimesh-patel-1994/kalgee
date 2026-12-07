using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Stock;

/// <summary>The contract's <c>StockItemType</c>; the database holds the same spelling.</summary>
public enum StockItemType
{
    [JsonStringEnumMemberName("finished-good")]
    FinishedGood,

    [JsonStringEnumMemberName("raw-material")]
    RawMaterial,

    [JsonStringEnumMemberName("packing")]
    Packing,

    [JsonStringEnumMemberName("label")]
    Label,
}

/// <summary>How an item's stock is held: batches for finished goods, lots for everything else.</summary>
public enum HoldingKind
{
    [JsonStringEnumMemberName("batch")]
    Batch,

    [JsonStringEnumMemberName("lot")]
    Lot,
}

/// <summary>
/// The stock row of one stockable item, made with its master (TS-016 step 8, OQ-51); the one row every posting locks (TS-017).
/// <see cref="StockPosting"/> is the only writer of <see cref="OnHandQty"/> (SD-106, architecture test BE-T-159).
/// </summary>
public sealed class StockItem : AuditedEntity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public required StockItemType ItemType { get; init; }

    /// <summary>The id of the master record: product, raw material, packing item or label.</summary>
    public required Guid RefId { get; init; }

    /// <summary>Copied from the master and kept in step with it until the first movement.</summary>
    public Guid UnitId { get; set; }

    public required HoldingKind HoldingKind { get; init; }

    public decimal OnHandQty { get; internal set; }

    public decimal MinStockQty { get; set; }

    public decimal ReorderQty { get; set; }
}
