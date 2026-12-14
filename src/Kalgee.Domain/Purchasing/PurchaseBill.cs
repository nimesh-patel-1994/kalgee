using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Purchasing;

/// <summary>
/// A supplier's bill with input GST (REQ-039, TS-027), either on one goods receipt or direct. Supplier GSTIN, state and every rate
/// and amount are the values of the day it was saved; only the attachment changes later.
/// </summary>
public sealed class PurchaseBill : AuditedEntity, ITenantOwned
{
    public const int MaxSupplierBillNumberLength = 40;

    public const int MaxLines = 100;

    public const decimal MaxRoundOff = 0.99m;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid SupplierId { get; init; }

    public required string SupplierBillNumber { get; init; }

    public DateOnly BillDate { get; init; }

    public DateOnly DueDate { get; init; }

    public Guid? GoodsReceiptId { get; init; }

    public string? SupplierGstin { get; init; }

    public required string SupplierStateCode { get; init; }

    public SupplyType SupplyType { get; init; }

    public decimal Freight { get; init; }

    public decimal FreightIgstRate { get; init; }

    public decimal FreightCgstAmount { get; init; }

    public decimal FreightSgstAmount { get; init; }

    public decimal FreightIgstAmount { get; init; }

    public decimal OtherCharges { get; init; }

    public decimal OtherChargesIgstRate { get; init; }

    public decimal OtherChargesCgstAmount { get; init; }

    public decimal OtherChargesSgstAmount { get; init; }

    public decimal OtherChargesIgstAmount { get; init; }

    public decimal RoundOff { get; init; }

    /// <summary>Sum of the lines' taxable values; freight and other charges are beside it.</summary>
    public decimal Subtotal { get; init; }

    /// <summary>Input tax of the lines, freight and other charges together; so are the SGST and IGST totals.</summary>
    public decimal CgstTotal { get; init; }

    public decimal SgstTotal { get; init; }

    public decimal IgstTotal { get; init; }

    public decimal GrandTotal { get; init; }

    public Guid? AttachmentFileId { get; set; }
}
