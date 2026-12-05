using Kalgee.Application.Common;
using Kalgee.Application.Notifications;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Subscriptions;

/// <summary>
/// The daily expiry, grace and suspension job (TS-008 step 7). It moves a subscription only when the company's local date asks
/// for it, so any number of runs on one day gives the same result. Paused subscriptions, deleted companies and companies with an
/// open offboarding request are left alone; after a cancelled request the next run catches up.
/// </summary>
[AllowCrossTenantQuery("Daily job: finds and advances the current subscriptions of every company.")]
public sealed class SubscriptionExpiryJob : IScheduledJob
{
    public const string JobName = "subscription-expiry";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly SubscriptionService _subscriptions;

    private readonly INotificationService _notifications;

    public SubscriptionExpiryJob(IAppDbContext db, IClock clock, SubscriptionService subscriptions, INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _subscriptions = subscriptions;
        _notifications = notifications;
    }

    public string Name => JobName;

    /// <summary>
    /// Index <c>ix_subscriptions_status_end</c>. No company's local date is more than a day ahead of the UTC date, so nothing
    /// that is over anywhere is missed.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken)
    {
        var horizon = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime).AddDays(1);
        return await _db.Subscriptions.IgnoreQueryFilters()
            .Where(s => (s.Status == SubscriptionStatus.Trial || s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Grace)
                && s.EndDate < horizon
                && _db.Companies.Any(c => c.Id == s.CompanyId && c.DeletedAt == null)
                && !_db.OffboardingRequests.Any(o => o.CompanyId == s.CompanyId
                    && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled))
            .OrderBy(s => s.EndDate).ThenBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var subscription = await _db.Subscriptions.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (subscription is null)
        {
            return false;
        }

        var company = await _db.Companies.FirstAsync(c => c.Id == subscription.CompanyId, cancellationToken);
        var from = subscription.Status;
        if (!subscription.Advance(_subscriptions.TodayFor(company)))
        {
            return false;
        }

        var (action, reason) = subscription.Status switch
        {
            SubscriptionStatus.Grace => ("grace", "The subscription period ended; the grace period is running."),
            SubscriptionStatus.Cancelled => ("end", "The cancelled subscription reached its end date."),
            _ => ("expire", "The subscription and its grace period ended."),
        };
        IReadOnlyList<EmailMessage> emails = [];
        if (subscription.Status == SubscriptionStatus.Expired)
        {
            // Saved together with the new status.
            var planName = await _db.Plans.Where(p => p.Id == subscription.PlanId).Select(p => p.Name).FirstAsync(cancellationToken);
            emails = await _notifications.NotifyAsync(
                await _notifications.CompanyAdminsAsync(company.Id, cancellationToken),
                NotificationTemplates.SubscriptionExpired(subscription.Id, planName, subscription.EndDate),
                cancellationToken);
        }

        await _subscriptions.RecordAsync(subscription, company, action, from, reason, actor: null, cancellationToken);
        await _notifications.SendEmailsAsync(emails, cancellationToken);
        return true;
    }
}
