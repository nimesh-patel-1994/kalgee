using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Approvals;

/// <summary>What a request asks to approve. PH-3 adds write-offs.</summary>
public enum ApprovalRequestType
{
    [JsonStringEnumMemberName("stock-adjustment")]
    StockAdjustment,

    [JsonStringEnumMemberName("stock-wastage")]
    StockWastage,

    /// <summary>Decided through the purchase order operations, not the stock inbox (OQ-58).</summary>
    [JsonStringEnumMemberName("purchase-order")]
    PurchaseOrder,
}

public enum ApprovalStatus
{
    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("rejected")]
    Rejected,

    [JsonStringEnumMemberName("failed")]
    Failed,
}

/// <summary>
/// One entry of the shared approval inbox (REQ-026, TS-017): decided once by the Company Admin (SEC-BE-020). One request per entity
/// (<c>ux_approval_requests_company_type_entity</c>).
/// </summary>
public sealed class ApprovalRequest : AuditedEntity, ITenantOwned
{
    public const int MinNoteLength = 3;

    public const int MaxNoteLength = 500;

    public Guid CompanyId { get; set; }

    public ApprovalRequestType RequestType { get; init; }

    /// <summary>The record to approve, for example the stock adjustment.</summary>
    public Guid EntityId { get; init; }

    public decimal Amount { get; init; }

    public Guid? RequestedBy { get; init; }

    public DateTimeOffset RequestedAt { get; init; }

    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Decided by the Super Admin through 'login as' (SEC-008).</summary>
    public bool ViaImpersonation { get; set; }

    /// <summary>The reason of a rejection, or of a failure when the stock had gone.</summary>
    public string? Note { get; set; }
}
