using Kalgee.Domain.Common;

namespace Kalgee.Domain.Subscriptions;

/// <summary>One row of <c>subscription_events</c>: the history of a company's subscriptions, only ever added to.</summary>
public sealed class SubscriptionEvent : Entity
{
    public required Guid CompanyId { get; init; }

    public required Guid SubscriptionId { get; init; }

    public required string Action { get; init; }

    public SubscriptionStatus? FromStatus { get; init; }

    public required SubscriptionStatus ToStatus { get; init; }

    /// <summary>JSON: the plan, cycle, price and end date after the change.</summary>
    public required string Details { get; init; }

    public required string Reason { get; init; }

    /// <summary>Null for the daily job.</summary>
    public Guid? ActorUserId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
