using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>One returned bill line: the quantity, the bill's net rate and the tax reversed at the bill line's rates.</summary>
public sealed class DebitNoteLine : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid DebitNoteId { get; init; }

    public Guid PurchaseBillLineId { get; init; }

    public decimal Quantity { get; init; }

    public decimal NetRate { get; init; }

    public decimal Taxable { get; init; }

    public decimal CgstAmount { get; init; }

    public decimal SgstAmount { get; init; }

    public decimal IgstAmount { get; init; }

    public override string AuditParentType => "debitNote";

    public override Guid AuditParentId => DebitNoteId;

    public override string AuditField => "lines";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{PurchaseBillLineId}: {Quantity:0.###} at {NetRate:0.####}");
}
