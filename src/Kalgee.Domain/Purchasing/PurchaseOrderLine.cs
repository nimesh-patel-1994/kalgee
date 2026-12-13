using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>
/// One item of a purchase order, one line per item. Rates are stored as applied (IGST 0 within the state, CGST and SGST 0 between
/// states), so the chosen rate is their sum. The audit trail records the lines on the order (TS-025 shared rules).
/// </summary>
public sealed class PurchaseOrderLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid PurchaseOrderId { get; init; }

    public short LineNo { get; init; }

    public Guid StockItemId { get; init; }

    public decimal Quantity { get; init; }

    public decimal Rate { get; init; }

    public decimal IgstRate { get; init; }

    public decimal CgstRate { get; init; }

    public decimal SgstRate { get; init; }

    public decimal Taxable { get; init; }

    public decimal TaxAmount { get; init; }

    /// <summary>Written by goods receipts (WB-2.1.2).</summary>
    public decimal ReceivedQty { get; set; }

    /// <summary>Written by purchase bills (WB-2.1.3).</summary>
    public decimal BilledQty { get; set; }

    public override string AuditParentType => "purchaseOrder";

    public override Guid AuditParentId => PurchaseOrderId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(
        CultureInfo.InvariantCulture, $"{StockItemId}: {Quantity:0.###} x {Rate:0.####} at {IgstRate + CgstRate + SgstRate:0.###}%");
}
