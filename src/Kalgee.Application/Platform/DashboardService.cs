using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

public sealed record RevenueByPlanDto(string PlanName, decimal TaxableValue);

public sealed record MonthCountDto(string Month, int Count);

public sealed record ExpiringCompanyDto(Guid CompanyId, string CompanyName, string PlanName, DateOnly EndDate);

/// <summary>Contract schema <c>PlatformDashboard</c>.</summary>
public sealed record PlatformDashboardDto(
    int TotalCompanies,
    int TrialCompanies,
    int ActiveCompanies,
    int ExpiredCompanies,
    int SuspendedCompanies,
    IReadOnlyList<RevenueByPlanDto> RevenueByPlan,
    IReadOnlyList<MonthCountDto> NewSignups,
    IReadOnlyList<ExpiringCompanyDto> ExpiringSoon);

public sealed record DashboardQuery(int? Days, DateOnly? From, DateOnly? To);

/// <summary>
/// The figures of the platform dashboard (TS-011 step 3). <c>from</c> and <c>to</c> (both included, by default the last 30 days)
/// bound the revenue only; deleted companies are not counted.
/// </summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: company counts and expiring subscriptions across all companies.")]
public sealed class DashboardService
{
    public const int DefaultDays = 7;
    public const int MaxDays = 90;
    public const int DefaultRangeDays = 30;
    public const int SignupMonths = 12;
    public const int MaxExpiring = 50;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly RevenueReader _revenue;

    public DashboardService(IAppDbContext db, IClock clock, RevenueReader revenue)
    {
        _db = db;
        _clock = clock;
        _revenue = revenue;
    }

    public async Task<PlatformDashboardDto> GetAsync(DashboardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var days = query.Days ?? DefaultDays;
        if (days is < 1 or > MaxDays)
        {
            throw new ValidationFailedException("days", $"days must be between 1 and {MaxDays}.");
        }

        var today = PlatformCalendar.DateOf(_clock.UtcNow);
        var to = query.To ?? today;
        var from = query.From ?? DateOnly.FromDayNumber(Math.Max(0, to.DayNumber - DefaultRangeDays));
        PlatformCalendar.EnsureRange(from, to);

        var companies = _db.Companies.AsNoTracking().Where(c => c.DeletedAt == null);
        var byStatus = await companies.GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);
        // A company the subscription suspended has expired; the latest suspension says who did it.
        var endedBySubscription = await companies
            .Where(c => c.Status == CompanyStatus.Suspended)
            .CountAsync(
                c => _db.CompanyStatusHistory.IgnoreQueryFilters()
                    .Where(h => h.CompanyId == c.Id && h.ToStatus == CompanyStatus.Suspended)
                    .OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id)
                    .Select(h => (StatusChangeSource?)h.Source)
                    .FirstOrDefault() == StatusChangeSource.Subscription,
                cancellationToken);

        var byPlan = (await _revenue.PaidAsync(from, to, cancellationToken)).GroupBy(r => r.PlanId).ToList();
        var names = await _db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        return new PlatformDashboardDto(
            byStatus.Values.Sum(),
            byStatus.GetValueOrDefault(CompanyStatus.Trial),
            byStatus.GetValueOrDefault(CompanyStatus.Active),
            byStatus.GetValueOrDefault(CompanyStatus.Expired) + endedBySubscription,
            byStatus.GetValueOrDefault(CompanyStatus.Suspended) - endedBySubscription,
            [.. byPlan.Select(g => new RevenueByPlanDto(names[g.Key], g.Sum(r => r.TaxableValue)))
                .OrderByDescending(r => r.TaxableValue).ThenBy(r => r.PlanName, StringComparer.OrdinalIgnoreCase)],
            await SignupsAsync(companies, today, cancellationToken),
            await ExpiringAsync(today, days, cancellationToken));
    }

    /// <summary>The last twelve months, this one included, a month without signups as zero.</summary>
    private static async Task<IReadOnlyList<MonthCountDto>> SignupsAsync(IQueryable<Company> companies, DateOnly today, CancellationToken cancellationToken)
    {
        var first = PlatformCalendar.MonthOf(today).AddMonths(1 - SignupMonths);
        var since = PlatformCalendar.StartOf(first);
        var created = (await companies.Where(c => c.CreatedAt >= since).Select(c => c.CreatedAt).ToListAsync(cancellationToken))
            .CountBy(moment => PlatformCalendar.MonthOf(PlatformCalendar.DateOf(moment)))
            .ToDictionary();
        return [.. PlatformCalendar.Months(first, today).Select(m => new MonthCountDto(PlatformCalendar.Label(m), created.GetValueOrDefault(m)))];
    }

    /// <summary>Trial and active subscriptions that end from today to <paramref name="days"/> days ahead, the soonest first.</summary>
    private async Task<IReadOnlyList<ExpiringCompanyDto>> ExpiringAsync(DateOnly today, int days, CancellationToken cancellationToken)
    {
        var last = today.AddDays(days);
        var rows = await (
                from subscription in _db.Subscriptions.IgnoreQueryFilters()
                join company in _db.Companies on subscription.CompanyId equals company.Id
                join plan in _db.Plans on subscription.PlanId equals plan.Id
                where (subscription.Status == SubscriptionStatus.Trial || subscription.Status == SubscriptionStatus.Active)
                    && subscription.EndDate >= today && subscription.EndDate <= last
                    && company.DeletedAt == null
                orderby subscription.EndDate, company.Name, company.Id
                select new { CompanyId = company.Id, CompanyName = company.Name, PlanName = plan.Name, subscription.EndDate })
            .Take(MaxExpiring)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ExpiringCompanyDto(r.CompanyId, r.CompanyName, r.PlanName, r.EndDate))];
    }
}
