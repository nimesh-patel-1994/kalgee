using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>One batch sent on a challan, with how much of it was invoiced and how much came back.</summary>
public sealed class DeliveryChallanLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid DeliveryChallanId { get; init; }

    public short LineNo { get; init; }

    public Guid ProductId { get; init; }

    public Guid StockItemId { get; init; }

    public Guid StockBatchId { get; init; }

    public required string BatchNumber { get; init; }

    public DateOnly ExpiryDate { get; init; }

    public decimal Quantity { get; init; }

    /// <summary>The selling price of the batch on the day, as information.</summary>
    public decimal Rate { get; init; }

    public decimal InvoicedQty { get; set; }

    public decimal ReturnedQty { get; set; }

    public decimal OpenQty => ChallanRules.OpenQty(Quantity, InvoicedQty, ReturnedQty);

    public override string AuditParentType => "deliveryChallan";

    public override Guid AuditParentId => DeliveryChallanId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{BatchNumber}: {Quantity:0.###} at {Rate:0.####}");
}
