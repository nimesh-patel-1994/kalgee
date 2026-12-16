using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>The contract's <c>PaymentMode</c> (listing 4.10).</summary>
public enum PaymentMode
{
    [JsonStringEnumMemberName("cash")]
    Cash,

    [JsonStringEnumMemberName("upi")]
    Upi,

    [JsonStringEnumMemberName("card")]
    Card,

    [JsonStringEnumMemberName("bank")]
    Bank,

    [JsonStringEnumMemberName("cheque")]
    Cheque,
}

/// <summary>
/// A payment to a supplier: full, partial or in advance (REQ-040, TS-028 step 2). Only <see cref="AllocatedAmount"/> changes after
/// it is saved, when more bills are settled from it; what is not allocated is the supplier's credit.
/// </summary>
public sealed class SupplierPayment : AuditedEntity, ITenantOwned
{
    public const int MaxReferenceLength = 40;

    public const int MaxNoteLength = 500;

    public const int MaxAllocations = 50;

    public const decimal MaxAmount = 99_999_999.99m;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid SupplierId { get; init; }

    public DateOnly PaidOn { get; init; }

    public decimal Amount { get; init; }

    public PaymentMode Mode { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    /// <summary>The part of <see cref="Amount"/> set against bills; never more than the amount.</summary>
    public decimal AllocatedAmount { get; set; }

    public decimal UnallocatedAmount => Amount - AllocatedAmount;
}
