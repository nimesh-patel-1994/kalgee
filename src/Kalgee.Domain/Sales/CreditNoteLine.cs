using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>One returned invoice line: the quantity, whether it went back into stock, and the tax reversed at the invoice line's rates.</summary>
public sealed class CreditNoteLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid CreditNoteId { get; init; }

    public Guid SalesInvoiceLineId { get; init; }

    public decimal Quantity { get; init; }

    /// <summary>False for damaged goods, which do not go back into stock.</summary>
    public bool Restocked { get; init; }

    public decimal Taxable { get; init; }

    public decimal CgstAmount { get; init; }

    public decimal SgstAmount { get; init; }

    public decimal IgstAmount { get; init; }

    public override string AuditParentType => "creditNote";

    public override Guid AuditParentId => CreditNoteId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{SalesInvoiceLineId}: {Quantity:0.###}{(Restocked ? string.Empty : " (not restocked)")}");
}
