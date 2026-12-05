using Kalgee.Application.Common;
using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Notifications;

/// <summary>
/// Reminds the Company Admin 7, 3 and 1 days before a trial or period ends, counted in the company's local dates (TS-009 step 6).
/// The dedupe key makes a second run of the same day silent.
/// </summary>
[AllowCrossTenantQuery("Daily job: finds the subscriptions of every company that end soon.")]
public sealed class SubscriptionReminderJob : IScheduledJob
{
    public const string JobName = "subscription-reminder";

    private static readonly int[] ReminderDays = [7, 3, 1];

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly SubscriptionService _subscriptions;
    private readonly INotificationService _notifications;

    public SubscriptionReminderJob(IAppDbContext db, IClock clock, SubscriptionService subscriptions, INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _subscriptions = subscriptions;
        _notifications = notifications;
    }

    public string Name => JobName;

    /// <summary>
    /// Index <c>ix_subscriptions_status_end</c>. A company's local date is at most a day away from the UTC date, so the window is
    /// a day wider on both sides. Companies being offboarded are left out.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var last = today.AddDays(ReminderDays.Max() + 1);
        return await _db.Subscriptions.IgnoreQueryFilters()
            .Where(s => (s.Status == SubscriptionStatus.Trial || s.Status == SubscriptionStatus.Active)
                && s.EndDate >= today && s.EndDate <= last
                && _db.Companies.Any(c => c.Id == s.CompanyId && c.DeletedAt == null)
                && !_db.OffboardingRequests.Any(o => o.CompanyId == s.CompanyId
                    && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled))
            .OrderBy(s => s.EndDate).ThenBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var subscription = await _db.Subscriptions.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (subscription is null)
        {
            return false;
        }

        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == subscription.CompanyId, cancellationToken);
        var days = subscription.EndDate.DayNumber - _subscriptions.TodayFor(company).DayNumber;
        if (!ReminderDays.Contains(days))
        {
            return false;
        }

        var planName = await _db.Plans.Where(p => p.Id == subscription.PlanId).Select(p => p.Name).FirstAsync(cancellationToken);
        var emails = await _notifications.NotifyAsync(
            await _notifications.CompanyAdminsAsync(company.Id, cancellationToken),
            NotificationTemplates.SubscriptionExpiring(subscription.Id, planName, subscription.EndDate, days),
            cancellationToken);
        var added = await _db.SaveChangesAsync(cancellationToken);
        await _notifications.SendEmailsAsync(emails, cancellationToken);
        return added > 0;
    }
}
