using Kalgee.Application.Common;
using Kalgee.Application.Notifications;
using Kalgee.Application.Stock;
using Kalgee.Domain.Alerts;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Alerts;

/// <summary>
/// Raises and resolves the low-stock and expiry alerts (TS-019 step 2, SEC-BE-022). Only the list of companies crosses tenants: the
/// runner gives every company its own scope and failure, and this job then reads and writes as that tenant. Safe to repeat: one open
/// alert per condition and each expiry threshold once per holding. New alerts notify the Company Admins once per company date.
/// </summary>
[AllowCrossTenantQuery("Daily job: lists the companies; every other read and write runs in that company's tenant scope.")]
public sealed class StockAlertJob : IScheduledJob
{
    public const string JobName = "stock-alerts";

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly INotificationService _notifications;

    public StockAlertJob(IAppDbContext db, RequestContext request, IClock clock, INotificationService notifications)
    {
        _notifications = notifications;
        _db = db;
        _request = request;
        _clock = clock;
    }

    public string Name => JobName;

    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken) =>
        await _db.Companies.IgnoreQueryFilters()
            .Where(c => c.DeletedAt == null
                && !_db.OffboardingRequests.Any(o => o.CompanyId == c.Id && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled))
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        _request.CompanyId = id;
        var now = _clock.UtcNow;
        var open = await _db.Alerts.Where(a => a.ResolvedAt == null).ToListAsync(cancellationToken);
        var low = await LowStockAsync(open, now, cancellationToken);
        var expiry = await ExpiryAsync(open, now, cancellationToken);
        IReadOnlyList<EmailMessage> emails = [];
        if (low + expiry > 0)
        {
            var today = await CompanyCalendar.TodayAsync(_db, id, now, cancellationToken);
            var admins = await _notifications.CompanyAdminsAsync(id, cancellationToken);
            emails = await _notifications.NotifyAsync(admins, NotificationTemplates.StockAlerts(today, low, expiry), cancellationToken);
        }

        var changed = await _db.SaveChangesAsync(cancellationToken) > 0;
        await _notifications.SendEmailsAsync(emails, CancellationToken.None); // after the commit
        return changed;
    }

    /// <summary>TS-019.Q1. Returns how many alerts were raised.</summary>
    private async Task<int> LowStockAsync(List<StockAlert> open, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var low = await _db.StockItems.AsNoTracking().Where(i => i.MinStockQty > 0 && i.OnHandQty < i.MinStockQty).ToListAsync(cancellationToken);
        var lowIds = low.Select(i => i.Id).ToHashSet();
        var alerted = new HashSet<Guid>();
        foreach (var alert in open.Where(a => a.Kind == AlertKind.LowStock))
        {
            alerted.Add(alert.StockItemId);
            if (!lowIds.Contains(alert.StockItemId))
            {
                alert.ResolvedAt = now;
            }
        }

        var fresh = low.Where(i => !alerted.Contains(i.Id))
            .Select(i => new StockAlert { Kind = AlertKind.LowStock, StockItemId = i.Id, OnHandAtRaise = i.OnHandQty, RaisedAt = now })
            .ToList();
        _db.Alerts.AddRange(fresh);
        return fresh.Count;
    }

    /// <summary>TS-019.Q2, with the days left counted in the company's timezone. Returns how many alerts were raised.</summary>
    private async Task<int> ExpiryAsync(List<StockAlert> open, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var settings = await _db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        List<int> thresholds = settings?.ExpiryAlertDays is { Length: > 0 } days ? [.. days.Select(d => (int)d)] : [30, 15, 7];
        var today = await CompanyCalendar.TodayAsync(_db, _request.CompanyId!.Value, now, cancellationToken);
        var last = today.AddDays(thresholds.Max());
        List<StockHolding> due =
        [
            .. await _db.StockBatches.AsNoTracking().Where(b => b.QtyOnHand > 0 && b.ExpiryDate <= last).ToListAsync(cancellationToken),
            .. await _db.InventoryLots.AsNoTracking().Where(l => l.QtyOnHand > 0 && l.ExpiryDate <= last).ToListAsync(cancellationToken),
        ];

        var openExpiry = open.Where(a => a.Kind == AlertKind.Expiry).ToList();
        var openIds = openExpiry.Select(a => a.HoldingId!.Value).Distinct().ToList();
        var empty = (await _db.StockBatches.Where(b => openIds.Contains(b.Id) && b.QtyOnHand == 0).Select(b => b.Id).ToListAsync(cancellationToken))
            .Concat(await _db.InventoryLots.Where(l => openIds.Contains(l.Id) && l.QtyOnHand == 0).Select(l => l.Id).ToListAsync(cancellationToken))
            .ToHashSet();
        foreach (var alert in openExpiry.Where(a => empty.Contains(a.HoldingId!.Value)))
        {
            alert.ResolvedAt = now;
        }

        var dueIds = due.Select(h => h.Id).ToList();
        var raised = (await _db.Alerts.Where(a => a.Kind == AlertKind.Expiry && dueIds.Contains(a.HoldingId!.Value))
                .Select(a => new { a.HoldingId, a.ThresholdDays })
                .ToListAsync(cancellationToken))
            .Select(a => (a.HoldingId!.Value, (int)a.ThresholdDays!.Value))
            .ToHashSet();
        var count = 0;
        foreach (var holding in due)
        {
            var expiry = holding.ExpiryDate!.Value;
            if (ExpiryThresholds.Pick(expiry.DayNumber - today.DayNumber, thresholds) is { } threshold && !raised.Contains((holding.Id, threshold)))
            {
                _db.Alerts.Add(new StockAlert
                {
                    Kind = AlertKind.Expiry,
                    StockItemId = holding.StockItemId,
                    HoldingId = holding.Id,
                    ThresholdDays = (short)threshold,
                    OnHandAtRaise = holding.QtyOnHand,
                    ExpiryDate = expiry,
                    RaisedAt = now,
                });
                count++;
            }
        }

        return count;
    }
}
