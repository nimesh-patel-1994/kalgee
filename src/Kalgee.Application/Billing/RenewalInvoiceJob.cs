using Kalgee.Application.Common;
using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>
/// Issues the invoice of the next period from 7 days before the end date, counted in the company's local dates, for a trial or
/// active subscription that is not cancelled (TS-010 step 4). A period gets one invoice, so any number of runs is safe.
/// </summary>
[AllowCrossTenantQuery("Daily job: finds the subscriptions of every company that end soon.")]
public sealed class RenewalInvoiceJob : IScheduledJob
{
    public const string JobName = "renewal-invoice";

    private const int DaysBeforeEnd = 7;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly SubscriptionService _subscriptions;
    private readonly InvoiceService _invoices;

    public RenewalInvoiceJob(IAppDbContext db, IClock clock, SubscriptionService subscriptions, InvoiceService invoices)
    {
        _db = db;
        _clock = clock;
        _subscriptions = subscriptions;
        _invoices = invoices;
    }

    public string Name => JobName;

    /// <summary>
    /// Index <c>ix_subscriptions_status_end</c>. A company's local date is at most a day away from the UTC date, so the window is
    /// a day wider on both sides. Subscriptions whose next period is already invoiced, and
    /// companies being offboarded, are left out.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var first = today.AddDays(-1);
        var last = today.AddDays(DaysBeforeEnd + 1);
        return await _db.Subscriptions.IgnoreQueryFilters()
            .Where(s => (s.Status == SubscriptionStatus.Trial || s.Status == SubscriptionStatus.Active)
                && !s.CancelAtEnd
                && s.EndDate >= first && s.EndDate <= last
                && _db.Companies.Any(c => c.Id == s.CompanyId && c.DeletedAt == null)
                && !_db.OffboardingRequests.Any(o => o.CompanyId == s.CompanyId
                    && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled)
                && !_db.SubscriptionInvoices.IgnoreQueryFilters().Any(i => i.SubscriptionId == s.Id && i.PeriodStart > s.EndDate))
            .OrderBy(s => s.EndDate).ThenBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var subscription = await _db.Subscriptions.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (subscription is not { Status: SubscriptionStatus.Trial or SubscriptionStatus.Active, CancelAtEnd: false })
        {
            return false;
        }

        var company = await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == subscription.CompanyId, cancellationToken);
        var days = subscription.EndDate.DayNumber - _subscriptions.TodayFor(company).DayNumber;
        if (days is < 0 or > DaysBeforeEnd)
        {
            return false;
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var issued = await _invoices.IssueRenewalAsync(subscription, company, subscription.EndDate.AddDays(1), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return issued;
    }
}
