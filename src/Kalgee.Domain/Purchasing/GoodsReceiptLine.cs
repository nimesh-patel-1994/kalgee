using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>One received batch or lot of a PO line; <see cref="UnitCost"/> is the PO rate at receipt.</summary>
public sealed class GoodsReceiptLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid GoodsReceiptId { get; init; }

    public Guid PurchaseOrderLineId { get; init; }

    public Guid StockItemId { get; init; }

    public decimal Quantity { get; init; }

    public decimal UnitCost { get; init; }

    /// <summary>Exactly one of the two: the lot or the batch this line made.</summary>
    public Guid? InventoryLotId { get; init; }

    public Guid? StockBatchId { get; init; }

    /// <summary>Written by purchase bills (WB-2.1.3).</summary>
    public decimal BilledQty { get; set; }

    public override string AuditParentType => "goodsReceipt";

    public override Guid AuditParentId => GoodsReceiptId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{StockItemId}: {Quantity:0.###} at {UnitCost:0.####}");
}
