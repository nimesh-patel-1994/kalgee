using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Sales;

/// <summary>
/// A GST sales invoice (REQ-041, TS-030). Buyer, seller, place of supply and every amount are the values of the day it was issued;
/// only a cancellation changes it.
/// </summary>
public sealed class SalesInvoice : AuditedEntity, ITenantOwned
{
    public const int MaxNumberLength = 20;

    public SalesInvoice()
    {
    }

    /// <summary>The id is made before the stock posting, which refers to it.</summary>
    public SalesInvoice(Guid id) => Id = id;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public DateOnly InvoiceDate { get; init; }

    public BillType BillType { get; init; }

    public InvoiceType InvoiceType { get; init; }

    public SalesInvoiceStatus Status { get; private set; }

    public Guid? CustomerId { get; init; }

    public required string BuyerName { get; init; }

    public string? BuyerMobile { get; init; }

    public string? BuyerEmail { get; init; }

    public string? BuyerGstin { get; init; }

    public string? BuyerAddress { get; init; }

    public string? BuyerStateCode { get; init; }

    public string? ShipToAddress { get; init; }

    public string? ShipToStateCode { get; init; }

    public required string SellerGstin { get; init; }

    public required string SellerStateCode { get; init; }

    public required string PlaceOfSupplyStateCode { get; init; }

    public SupplyType SupplyType { get; init; }

    public bool PricesIncludeTax { get; init; }

    public decimal TaxableTotal { get; init; }

    public decimal CgstTotal { get; init; }

    public decimal SgstTotal { get; init; }

    public decimal IgstTotal { get; init; }

    public decimal ChargesTotal { get; init; }

    public decimal RoundOff { get; init; }

    public decimal GrandTotal { get; init; }

    public DateOnly DueDate { get; init; }

    public string? Notes { get; init; }

    public string? TransporterName { get; init; }

    public string? TransporterId { get; init; }

    public string? VehicleNumber { get; init; }

    public string? EwayBillNumber { get; init; }

    /// <summary>Reserved for the e-invoice module (OQ-91): nothing writes these four in PH-2.</summary>
    public string? Irn { get; init; }

    public string? AckNumber { get; init; }

    public DateTimeOffset? AckDate { get; init; }

    public string? SignedQr { get; init; }

    /// <summary>Written from WB-2.2.4.</summary>
    public Guid? DeliveryChallanId { get; init; }

    public SalesSource Source { get; init; }

    /// <summary>The request key of an offline bill (WB-2.2.3).</summary>
    public Guid? ClientId { get; init; }

    public string? ProvisionalNumber { get; init; }

    /// <summary>The device's time, stored only (REQ-146).</summary>
    public DateTimeOffset? DeviceCreatedAt { get; init; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public Guid? CancelledBy { get; private set; }

    public string? CancelReason { get; private set; }

    public void Cancel(string reason, Guid? userId, DateTimeOffset now)
    {
        if (Status != SalesInvoiceStatus.Issued)
        {
            throw new InvalidOperationException("Only an issued invoice is cancelled.");
        }

        Status = SalesInvoiceStatus.Cancelled;
        CancelReason = reason;
        CancelledBy = userId;
        CancelledAt = now;
    }
}
