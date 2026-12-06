using Kalgee.Domain.Common;

namespace Kalgee.Domain.Stock;

public enum StockItemType
{
    FinishedGood,
    RawMaterial,
    Packing,
    Label,
}

/// <summary>How an item's stock is held: batches for finished goods, lots for everything else.</summary>
public enum HoldingKind
{
    Batch,
    Lot,
}

/// <summary>
/// The stock row of one stockable item, made with its master (TS-016 step 8, OQ-51); the one row every posting locks (TS-017). Only
/// the row exists in WB-1.4.1; the stock engine of WB-1.4.2 is the only writer of <see cref="OnHandQty"/>.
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
