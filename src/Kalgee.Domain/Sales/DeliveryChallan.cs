using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>Why stock was sent out without a sale (OQ-96).</summary>
public enum ChallanPurpose
{
    [JsonStringEnumMemberName("exhibition")]
    Exhibition,

    [JsonStringEnumMemberName("on-approval")]
    OnApproval,

    [JsonStringEnumMemberName("other")]
    Other,
}

public enum ChallanStatus
{
    [JsonStringEnumMemberName("open")]
    Open,

    [JsonStringEnumMemberName("closed")]
    Closed,
}

/// <summary>
/// Stock sent out without a sale, for an exhibition or on approval (REQ-088, TS-033 step 2). The stock has left what is available;
/// what is sold is invoiced from the challan and what is not comes back to the same batches. It is closed when nothing is left open.
/// </summary>
public sealed class DeliveryChallan : AuditedEntity, ITenantOwned
{
    public const int MaxConsigneeNameLength = 120;

    public const int MaxConsigneeAddressLength = 400;

    public const int MaxNotesLength = 500;

    public const int MaxLines = 100;

    /// <summary>The series code of challan numbers (<c>DC/2627/00001</c>).</summary>
    public const string SeriesCode = "DC";

    public DeliveryChallan()
    {
    }

    /// <summary>The id is made before the stock posting, which refers to it.</summary>
    public DeliveryChallan(Guid id) => Id = id;

    public Guid CompanyId { get; set; }

    public required string Number { get; init; }

    public DateOnly ChallanDate { get; init; }

    public ChallanPurpose Purpose { get; init; }

    public Guid? CustomerId { get; init; }

    public required string ConsigneeName { get; init; }

    public string? ConsigneeAddress { get; init; }

    public ChallanStatus Status { get; set; }

    /// <summary>The information value of the stock sent (quantity × rate); no tax.</summary>
    public decimal ValueTotal { get; init; }

    public string? Notes { get; init; }
}
