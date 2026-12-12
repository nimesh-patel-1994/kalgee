using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Alerts;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Alerts;

/// <summary>The alert list and acknowledgement (TS-019 step 3).</summary>
public sealed class AlertService
{
    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IAuditWriter _audit;

    public AlertService(IAppDbContext db, RequestContext request, IClock clock, IAuditWriter audit)
    {
        _db = db;
        _request = request;
        _clock = clock;
        _audit = audit;
    }

    /// <summary>TS-019.Q4: newest first; <c>open</c> (the default) is everything not resolved.</summary>
    public async Task<PageResult<StockAlertDto>> ListAsync(int? page, int? pageSize, string? status, string? kind, string? itemType, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var wantedKind = ContractEnums.Parse<AlertKind>(kind, "kind");
        var type = ContractEnums.Parse<StockItemType>(itemType, "itemType");
        var alerts = _db.Alerts.AsNoTracking();
        alerts = (string.IsNullOrWhiteSpace(status) ? "open" : status) switch
        {
            "open" => alerts.Where(a => a.ResolvedAt == null),
            "acknowledged" => alerts.Where(a => a.ResolvedAt == null && a.AcknowledgedAt != null),
            "resolved" => alerts.Where(a => a.ResolvedAt != null),
            "all" => alerts,
            _ => throw new ValidationFailedException("status", "status must be one of: open, acknowledged, resolved, all."),
        };
        if (wantedKind is { } k)
        {
            alerts = alerts.Where(a => a.Kind == k);
        }

        if (type is { } t)
        {
            alerts = alerts.Where(a => _db.StockItems.Any(i => i.Id == a.StockItemId && i.ItemType == t));
        }

        var total = await alerts.LongCountAsync(cancellationToken);
        var rows = await alerts.OrderByDescending(a => a.RaisedAt).ThenByDescending(a => a.Id).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
        return PageResult<StockAlertDto>.From(await ToDtosAsync(rows, cancellationToken), request, total);
    }

    /// <summary>Records who saw it and when, once; the alert stays until its condition ends.</summary>
    public async Task<StockAlertDto> AcknowledgeAsync(Guid alertId, CancellationToken cancellationToken)
    {
        var alert = await _db.Alerts.FirstOrDefaultAsync(a => a.Id == alertId, cancellationToken) ?? throw new NotFoundException();
        if (alert.AcknowledgedAt is null)
        {
            alert.AcknowledgedAt = _clock.UtcNow;
            alert.AcknowledgedBy = _request.UserId;
            // The writer saves, so the acknowledgement and its audit entry are one write.
            await _audit.WriteAsync(
                new SecurityEvent("alert-acknowledged", _request.UserId, _request.CompanyId) { EntityType = "stockAlert", EntityId = alert.Id },
                cancellationToken);
        }

        return (await ToDtosAsync([alert], cancellationToken))[0];
    }

    private async Task<List<StockAlertDto>> ToDtosAsync(IReadOnlyList<StockAlert> rows, CancellationToken cancellationToken)
    {
        var itemIds = rows.Select(a => a.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var byId = items.ToDictionary(i => i.Id);
        var numbers = await HoldingNumbers.ReadAsync(_db, [.. rows.Where(a => a.HoldingId != null).Select(a => a.HoldingId!.Value)], cancellationToken);
        var userIds = rows.Where(a => a.AcknowledgedBy != null).Select(a => a.AcknowledgedBy!.Value).Distinct().ToList();
        var names = await _db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        return [.. rows.Select(a => new StockAlertDto(a.Id, a.Kind, a.Status, a.StockItemId, byId[a.StockItemId].ItemType, infos[a.StockItemId].Name, a.RaisedAt)
        {
            HoldingId = a.HoldingId,
            HoldingNumber = a.HoldingId is { } holding ? numbers.GetValueOrDefault(holding) : null,
            ThresholdDays = a.ThresholdDays,
            OnHandQty = a.OnHandAtRaise,
            MinStockQty = a.Kind == AlertKind.LowStock ? byId[a.StockItemId].MinStockQty : null,
            ExpiryDate = a.ExpiryDate,
            AcknowledgedAt = a.AcknowledgedAt,
            AcknowledgedByName = a.AcknowledgedBy is { } by ? names.GetValueOrDefault(by) : null,
            ResolvedAt = a.ResolvedAt,
        })];
    }
}
