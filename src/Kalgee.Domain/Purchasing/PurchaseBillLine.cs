using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>One line of a purchase bill with its tax as saved. Rates are stored as applied (IGST or CGST and SGST).</summary>
public sealed class PurchaseBillLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid PurchaseBillId { get; init; }

    public short LineNo { get; init; }

    public Guid StockItemId { get; init; }

    /// <summary>The product's HSN code on the day of the bill; finished goods only.</summary>
    public string? HsnCode { get; init; }

    /// <summary>On a bill of a goods receipt only.</summary>
    public Guid? GoodsReceiptLineId { get; init; }

    /// <summary>Exactly one of the two: the holding of the receipt line, or the one a direct line made.</summary>
    public Guid? InventoryLotId { get; init; }

    public Guid? StockBatchId { get; init; }

    public decimal Quantity { get; init; }

    public decimal Rate { get; init; }

    public decimal Discount { get; init; }

    public decimal NetRate { get; init; }

    public decimal Taxable { get; init; }

    public decimal IgstRate { get; init; }

    public decimal CgstRate { get; init; }

    public decimal SgstRate { get; init; }

    public decimal CgstAmount { get; init; }

    public decimal SgstAmount { get; init; }

    public decimal IgstAmount { get; init; }

    /// <summary>Written by debit notes (WB-2.1.4).</summary>
    public decimal ReturnedQty { get; set; }

    public override string AuditParentType => "purchaseBill";

    public override Guid AuditParentId => PurchaseBillId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(
        CultureInfo.InvariantCulture, $"{StockItemId}: {Quantity:0.###} x {Rate:0.####} at {IgstRate + CgstRate + SgstRate:0.###}%");
}
