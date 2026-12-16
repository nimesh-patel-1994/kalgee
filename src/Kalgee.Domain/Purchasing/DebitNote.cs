using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>
/// A return of goods to the supplier against one purchase bill (REQ-040, TS-028 step 1). Saved once, with the tax of the bill's own
/// rates; it reduces what is owed to the supplier by its grand total.
/// </summary>
public sealed class DebitNote : AuditedEntity, ITenantOwned
{
    public const int MaxReasonLength = 500;

    public const int MinReasonLength = 3;

    public const int MaxLines = 100;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid PurchaseBillId { get; init; }

    public Guid SupplierId { get; init; }

    public DateOnly NoteDate { get; init; }

    public required string Reason { get; init; }

    public decimal TaxableTotal { get; init; }

    public decimal CgstTotal { get; init; }

    public decimal SgstTotal { get; init; }

    public decimal IgstTotal { get; init; }

    public decimal GrandTotal { get; init; }
}
