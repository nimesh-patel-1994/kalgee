using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Stock;

public enum AdjustmentKind
{
    [JsonStringEnumMemberName("adjustment")]
    Adjustment,

    [JsonStringEnumMemberName("wastage")]
    Wastage,
}

public enum AdjustmentDirection
{
    [JsonStringEnumMemberName("add")]
    Add,

    [JsonStringEnumMemberName("reduce")]
    Reduce,
}

/// <summary>The contract's <c>WastageReason</c>; <c>misprint</c> only for labels (TS-018 step 6).</summary>
public enum WastageReason
{
    [JsonStringEnumMemberName("wastage")]
    Wastage,

    [JsonStringEnumMemberName("spoilage")]
    Spoilage,

    [JsonStringEnumMemberName("misprint")]
    Misprint,

    [JsonStringEnumMemberName("damage")]
    Damage,
}

/// <summary>The contract's <c>AdjustmentStatus</c>.</summary>
public enum AdjustmentStatus
{
    [JsonStringEnumMemberName("pending-approval")]
    PendingApproval,

    [JsonStringEnumMemberName("applied")]
    Applied,

    [JsonStringEnumMemberName("rejected")]
    Rejected,

    [JsonStringEnumMemberName("failed")]
    Failed,
}

/// <summary>
/// An adjustment with its reason and value (REQ-026, TS-017 MS-1.4 step 5): applied at once, or waiting for the Company Admin when a
/// staff member's value is above the approval value. Kind <c>wastage</c> arrives with WB-1.4.3 (TS-018 step 6).
/// </summary>
public sealed class StockAdjustment : AuditedEntity, ITenantOwned
{
    public const int MinReasonLength = 3;

    public const int MaxReasonLength = 500;

    public Guid CompanyId { get; set; }

    public AdjustmentKind Kind { get; init; } = AdjustmentKind.Adjustment;

    public Guid StockItemId { get; init; }

    public AdjustmentDirection Direction { get; init; }

    public decimal Quantity { get; init; }

    /// <summary>The cost per unit of an add (the holding's or the new line's); null for a reduce, whose lines can differ.</summary>
    public decimal? UnitCost { get; init; }

    /// <summary>Quantity × unit cost, rounded to paise; compared with the approval value.</summary>
    public decimal Value { get; init; }

    public required string Reason { get; init; }

    /// <summary>Of a wastage entry (WB-1.4.3).</summary>
    public WastageReason? WastageReason { get; init; }

    /// <summary>The holding an add increases, or the one an add with a new holding made once applied.</summary>
    public Guid? HoldingId { get; set; }

    /// <summary>The holding a reduce is pinned to; without it the reduce runs FEFO.</summary>
    public Guid? PinnedHoldingId { get; init; }

    /// <summary>An add with a new holding that waits for approval keeps the line here (JSON of the request's <c>HoldingInput</c>).</summary>
    public string? NewHolding { get; init; }

    public AdjustmentStatus Status { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    public string? FailureReason { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
}
