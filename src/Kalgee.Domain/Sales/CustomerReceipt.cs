using Kalgee.Domain.Common;
using Kalgee.Domain.Purchasing;

namespace Kalgee.Domain.Sales;

/// <summary>
/// Money received from a customer: full, partial or in advance (REQ-044, TS-032 step 1). Only <see cref="AllocatedAmount"/> changes
/// after it is saved, when more invoices are settled from it; what is not allocated is the customer's advance. The automatic receipt
/// of a cash bill has <see cref="SalesInvoiceId"/> set and may have no customer (a walk-in).
/// </summary>
public sealed class CustomerReceipt : AuditedEntity, ITenantOwned
{
    public const int MaxReferenceLength = 40;

    public const int MaxNoteLength = 500;

    public const int MaxAllocations = 50;

    public const decimal MaxAmount = 99_999_999.99m;

    /// <summary>The series code of receipt numbers (<c>RCT/2627/00001</c>).</summary>
    public const string SeriesCode = "RCT";

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Set on the automatic receipt of a cash bill.</summary>
    public Guid? SalesInvoiceId { get; init; }

    public DateOnly ReceivedOn { get; init; }

    public decimal Amount { get; init; }

    public PaymentMode Mode { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    /// <summary>The part of <see cref="Amount"/> set against invoices; never more than the amount.</summary>
    public decimal AllocatedAmount { get; set; }

    public decimal UnallocatedAmount => Amount - AllocatedAmount;
}
