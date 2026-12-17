using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>Another charge of a sales invoice, for example packing (OQ-82).</summary>
public sealed class SalesInvoiceCharge : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid SalesInvoiceId { get; init; }

    /// <summary>The position in the request, so charges print in the order they were entered.</summary>
    public short LineNo { get; init; }

    public required string Label { get; init; }

    public decimal Amount { get; init; }

    public decimal IgstRate { get; init; }

    public decimal CgstRate { get; init; }

    public decimal SgstRate { get; init; }

    public decimal CgstAmount { get; init; }

    public decimal SgstAmount { get; init; }

    public decimal IgstAmount { get; init; }

    public override string AuditParentType => "salesInvoice";

    public override Guid AuditParentId => SalesInvoiceId;

    public override string AuditField => "charges";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{Label}: {Amount:0.00}");
}
