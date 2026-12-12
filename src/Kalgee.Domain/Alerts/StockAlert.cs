using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Alerts;

public enum AlertKind
{
    [JsonStringEnumMemberName("low-stock")]
    LowStock,

    [JsonStringEnumMemberName("expiry")]
    Expiry,
}

/// <summary>What an alert is now: resolved when the condition ended, else acknowledged when someone saw it, else open.</summary>
public enum AlertStatus
{
    [JsonStringEnumMemberName("open")]
    Open,

    [JsonStringEnumMemberName("acknowledged")]
    Acknowledged,

    [JsonStringEnumMemberName("resolved")]
    Resolved,
}

/// <summary>
/// A low-stock or expiry alert raised by the daily job (TS-019 step 2). Not audited: the job writes it, and an acknowledgement is
/// recorded as an event in the audit log.
/// </summary>
public sealed class StockAlert : Entity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public AlertKind Kind { get; init; }

    public Guid StockItemId { get; init; }

    /// <summary>The lot or batch of an expiry alert.</summary>
    public Guid? HoldingId { get; init; }

    /// <summary>Expiry: the threshold reached (30, 15, 7 ...), 0 once expired.</summary>
    public short? ThresholdDays { get; init; }

    public decimal? OnHandAtRaise { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public DateTimeOffset RaisedAt { get; init; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public Guid? AcknowledgedBy { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public AlertStatus Status => ResolvedAt is not null ? AlertStatus.Resolved : AcknowledgedAt is not null ? AlertStatus.Acknowledged : AlertStatus.Open;
}
