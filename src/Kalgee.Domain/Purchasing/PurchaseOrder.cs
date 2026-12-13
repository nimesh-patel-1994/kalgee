using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

public enum PurchaseOrderStatus
{
    [JsonStringEnumMemberName("draft")]
    Draft,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("partly-received")]
    PartlyReceived,

    [JsonStringEnumMemberName("closed")]
    Closed,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}

/// <summary>Where the approval of a draft stands (TS-025 step 2).</summary>
public enum PurchaseOrderApproval
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

/// <summary>A purchase order to a supplier (REQ-038, TS-025). Totals are the sums of the rounded lines, stored when saved.</summary>
public sealed class PurchaseOrder : AuditedEntity, ITenantOwned
{
    public const int MaxNotesLength = 1000;

    public const int MaxNumberLength = 20;

    public const int MaxLines = 100;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public Guid SupplierId { get; set; }

    public DateOnly OrderDate { get; set; }

    public DateOnly? ExpectedDate { get; set; }

    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;

    public PurchaseOrderApproval Approval { get; set; } = PurchaseOrderApproval.None;

    public Guid? ApprovalRequestId { get; set; }

    public string? RejectionNote { get; set; }

    /// <summary>The low-stock alert a draft was made from; one not cancelled order per alert.</summary>
    public Guid? SourceAlertId { get; init; }

    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal GrandTotal { get; set; }
}
