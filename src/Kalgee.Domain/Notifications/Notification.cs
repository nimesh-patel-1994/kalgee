using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Notifications;

/// <summary>The contract's <c>NotificationType</c>; the database holds the same spelling.</summary>
public enum NotificationType
{
    [JsonStringEnumMemberName("subscription-expiring")]
    SubscriptionExpiring,

    [JsonStringEnumMemberName("subscription-expired")]
    SubscriptionExpired,

    [JsonStringEnumMemberName("payment-received")]
    PaymentReceived,

    [JsonStringEnumMemberName("approval-requested")]
    ApprovalRequested,

    [JsonStringEnumMemberName("approval-decided")]
    ApprovalDecided,

    [JsonStringEnumMemberName("stock-alerts")]
    StockAlerts,
}

/// <summary>Rules per notification type (TS-009 step 5).</summary>
public static class NotificationTypes
{
    /// <summary>Whether a user without a preference row for the type gets it by email: yes, except <c>approval-decided</c>.</summary>
    public static bool EmailDefault(NotificationType type) => type != NotificationType.ApprovalDecided;
}

/// <summary>
/// One in-app notification of one user (TS-009 step 5). Not <see cref="ITenantOwned"/>: jobs and platform actions write it without
/// a tenant context; it has the same fail-closed query filter.
/// </summary>
public sealed class Notification : AuditedEntity
{
    public Guid CompanyId { get; set; }

    public Guid UserId { get; set; }

    public NotificationType Type { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    /// <summary>An app-relative path.</summary>
    public string? Link { get; set; }

    /// <summary>A user gets one notification per key (index <c>ux_notifications_dedupe</c>).</summary>
    public string? DedupeKey { get; set; }

    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>Whether a user wants a type by email; without a row, <see cref="NotificationTypes.EmailDefault"/> decides. In-app notifications cannot be switched off.</summary>
public sealed class NotificationPreference : AuditedEntity
{
    public Guid CompanyId { get; set; }

    public Guid UserId { get; set; }

    public NotificationType Type { get; set; }

    public bool EmailEnabled { get; set; }
}
