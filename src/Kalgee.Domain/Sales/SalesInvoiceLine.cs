using System.Globalization;

using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

/// <summary>One batch of a sales invoice (OQ-71), with the product, batch and tax values of the day.</summary>
public sealed class SalesInvoiceLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid SalesInvoiceId { get; init; }

    public short LineNo { get; init; }

    /// <summary>The request line it came from; a split gives several lines with one index.</summary>
    public short RequestLineIndex { get; init; }

    public Guid ProductId { get; init; }

    public Guid StockItemId { get; init; }

    public Guid StockBatchId { get; init; }

    public required string BatchNumber { get; init; }

    public DateOnly ExpiryDate { get; init; }

    public decimal Mrp { get; init; }

    public required string ItemName { get; init; }

    public required string HsnCode { get; init; }

    public required string UnitCode { get; init; }

    public decimal Quantity { get; init; }

    public decimal Rate { get; init; }

    public decimal Discount { get; init; }

    public TaxType TaxType { get; init; }

    public decimal Taxable { get; init; }

    public decimal IgstRate { get; init; }

    public decimal CgstRate { get; init; }

    public decimal SgstRate { get; init; }

    public decimal CgstAmount { get; init; }

    public decimal SgstAmount { get; init; }

    public decimal IgstAmount { get; init; }

    public decimal LineTotal { get; init; }

    /// <summary>Written by credit notes (WB-2.2.4).</summary>
    public decimal ReturnedQty { get; set; }

    /// <summary>Written from WB-2.2.4.</summary>
    public Guid? DeliveryChallanLineId { get; init; }

    public override string AuditParentType => "salesInvoice";

    public override Guid AuditParentId => SalesInvoiceId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(
        CultureInfo.InvariantCulture, $"{ItemName} ({BatchNumber}): {Quantity:0.###} x {Rate:0.####} at {IgstRate + CgstRate + SgstRate:0.###}%");
}
