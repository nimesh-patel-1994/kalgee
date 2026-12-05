using System.Text.Json;

using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

/// <summary>What a subscription was from one change on, read from its history rows.</summary>
internal sealed record SubscriptionState(Guid CompanyId, DateTimeOffset At, SubscriptionStatus? From, SubscriptionStatus To, Guid PlanId)
{
    public bool IsCurrent => To is SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace or SubscriptionStatus.Paused;

    /// <summary>This change is the one that ended it.</summary>
    public bool EndsIt => Ended(To) && !Ended(From);

    /// <summary>The changes of each subscription, oldest first.</summary>
    public static async Task<ILookup<Guid, SubscriptionState>> ReadAsync(IQueryable<SubscriptionEvent> events, CancellationToken cancellationToken)
    {
        var rows = await events.AsNoTracking()
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new { e.SubscriptionId, e.CompanyId, e.OccurredAt, e.FromStatus, e.ToStatus, e.Details })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(
            r => r.SubscriptionId,
            r => new SubscriptionState(r.CompanyId, r.OccurredAt, r.FromStatus, r.ToStatus, PlanIdOf(r.Details)));
    }

    private static bool Ended(SubscriptionStatus? status) => status is SubscriptionStatus.Expired or SubscriptionStatus.Cancelled;

    private static Guid PlanIdOf(string details)
    {
        using var json = JsonDocument.Parse(details);
        return json.RootElement.GetProperty("planId").GetGuid();
    }
}
