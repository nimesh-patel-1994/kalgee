using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

public enum PlatformReportKind
{
    [JsonStringEnumMemberName("revenue")]
    Revenue,

    [JsonStringEnumMemberName("churn")]
    Churn,

    [JsonStringEnumMemberName("plan-distribution")]
    PlanDistribution,
}

public sealed record ReportRowDto(string Label, decimal Value)
{
    public int? Count { get; init; }
}

/// <summary>Contract schema <c>PlatformReport</c>.</summary>
public sealed record PlatformReportDto(PlatformReportKind Report, DateOnly From, DateOnly To, IReadOnlyList<ReportRowDto> Rows);

/// <summary>
/// The platform reports (TS-011 step 4), both days of the range included. Rows:
/// revenue: one per month, <c>value</c> the taxable value and <c>count</c> the paid invoices issued in the range;
/// churn: one per calendar month the range touches (the whole month), <c>value</c> the share (0 to 1; 0 when none was current at
/// its start) and <c>count</c> the subscriptions that expired or were cancelled;
/// plan distribution: one per plan with a subscription current at the end of <c>to</c>, <c>value</c> its share and <c>count</c>.
/// </summary>
[AllowCrossTenantQuery("Platform reports for the Super Admin: subscription history across all companies.")]
public sealed class ReportService
{
    private const int ShareDecimals = 4;

    private readonly IAppDbContext _db;
    private readonly RevenueReader _revenue;

    public ReportService(IAppDbContext db, RevenueReader revenue)
    {
        _db = db;
        _revenue = revenue;
    }

    public async Task<PlatformReportDto> GetAsync(string report, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        PlatformReportKind kind = report switch
        {
            "revenue" => PlatformReportKind.Revenue,
            "churn" => PlatformReportKind.Churn,
            "plan-distribution" => PlatformReportKind.PlanDistribution,
            _ => throw new ValidationFailedException("report", "report must be revenue, churn or plan-distribution."),
        };
        PlatformCalendar.EnsureRange(from, to);
        var rows = kind switch
        {
            PlatformReportKind.Revenue => await RevenueAsync(from, to, cancellationToken),
            PlatformReportKind.Churn => await ChurnAsync(from, to, cancellationToken),
            _ => await PlanDistributionAsync(to, cancellationToken),
        };
        return new PlatformReportDto(kind, from, to, rows);
    }

    private async Task<IReadOnlyList<ReportRowDto>> RevenueAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var paid = (await _revenue.PaidAsync(from, to, cancellationToken)).ToLookup(r => PlatformCalendar.MonthOf(r.IssueDate));
        return [.. PlatformCalendar.Months(from, to)
            .Select(m => new ReportRowDto(PlatformCalendar.Label(m), paid[m].Sum(r => r.TaxableValue)) { Count = paid[m].Count() })];
    }

    /// <summary>Subscriptions that ended in a month, divided by those current when it began.</summary>
    private async Task<IReadOnlyList<ReportRowDto>> ChurnAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var months = PlatformCalendar.Months(from, to).ToList();
        var history = await HistoryBeforeAsync(PlatformCalendar.StartOf(months[^1].AddMonths(1)), cancellationToken);
        var deleted = await DeletedCompaniesAsync(cancellationToken);
        return [.. months.Select(month =>
        {
            var start = PlatformCalendar.StartOf(month);
            var next = PlatformCalendar.StartOf(month.AddMonths(1));
            var atStart = history.Count(s => s.LastOrDefault(c => c.At < start) is { IsCurrent: true } state && !IsDeleted(deleted, state.CompanyId, start));
            var ended = history.Count(s => s.Any(c => c.At >= start && c.At < next && c.EndsIt));
            return new ReportRowDto(PlatformCalendar.Label(month), Share(ended, atStart)) { Count = ended };
        })];
    }

    private async Task<IReadOnlyList<ReportRowDto>> PlanDistributionAsync(DateOnly to, CancellationToken cancellationToken)
    {
        var end = PlatformCalendar.StartOf(to.AddDays(1));
        var history = await HistoryBeforeAsync(end, cancellationToken);
        var deleted = await DeletedCompaniesAsync(cancellationToken);
        var current = history.Select(s => s.Last())
            .Where(s => s.IsCurrent && !IsDeleted(deleted, s.CompanyId, end))
            .ToList();
        var names = await _db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        return [.. current.CountBy(s => s.PlanId)
            .Select(p => new ReportRowDto(names[p.Key], Share(p.Value, current.Count)) { Count = p.Value })
            .OrderByDescending(r => r.Count).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)];
    }

    // shortcut(BE-029): the whole subscription history up to the end of the range is read into memory; upgrade to SQL aggregates
    // when a report is measured slow.
    private Task<ILookup<Guid, SubscriptionState>> HistoryBeforeAsync(DateTimeOffset end, CancellationToken cancellationToken) =>
        SubscriptionState.ReadAsync(_db.SubscriptionEvents.IgnoreQueryFilters().Where(e => e.OccurredAt < end), cancellationToken);

    private Task<Dictionary<Guid, DateTimeOffset>> DeletedCompaniesAsync(CancellationToken cancellationToken) =>
        _db.Companies.AsNoTracking().Where(c => c.DeletedAt != null).ToDictionaryAsync(c => c.Id, c => c.DeletedAt!.Value, cancellationToken);

    private static bool IsDeleted(Dictionary<Guid, DateTimeOffset> deleted, Guid companyId, DateTimeOffset at) =>
        deleted.TryGetValue(companyId, out var when) && when < at;

    private static decimal Share(int part, int whole) => whole == 0 ? 0 : Math.Round((decimal)part / whole, ShareDecimals);
}
