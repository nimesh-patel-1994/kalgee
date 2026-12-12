using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// Wastage, spoilage, misprint and damage (TS-018 steps 6 and 7): a reduce adjustment of kind <c>wastage</c> on the adjustment path, so
/// FEFO, no negative stock and the approval value apply unchanged; and the list of what was posted.
/// </summary>
public sealed class WastageService
{
    private readonly IAppDbContext _db;
    private readonly AdjustmentService _adjustments;
    private readonly IClock _clock;

    public WastageService(IAppDbContext db, AdjustmentService adjustments, IClock clock)
    {
        _db = db;
        _adjustments = adjustments;
        _clock = clock;
    }

    /// <returns>The adjustment and the status of the answer: 201 posted, 202 waiting for approval.</returns>
    public async Task<(StockAdjustmentDto Adjustment, int Status)> RecordAsync(WastageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.StockItemId, cancellationToken) ?? throw new NotFoundException();
        if (request.Reason == WastageReason.Misprint && item.ItemType != StockItemType.Label)
        {
            throw new ValidationFailedException("reason", "Only labels can be misprinted.");
        }

        return await _adjustments.CreateAsync(
            new StockAdjustmentRequest
            {
                StockItemId = item.Id,
                Direction = AdjustmentDirection.Reduce,
                Quantity = request.Quantity,
                Reason = request.Note ?? string.Empty,
                HoldingId = request.HoldingId,
            },
            request.Reason,
            cancellationToken);
    }

    /// <summary>TS-018.Q2: the wastage movements of a date range of at most 366 days, newest first.</summary>
    public async Task<PageResult<WastageEntryDto>> ListAsync(WastageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var itemType = ContractEnums.Parse<StockItemType>(query.ItemType, "itemType");
        var reason = ContractEnums.Parse<WastageReason>(query.Reason, "reason");
        var (from, to) = AuditQueryService.Range(_clock.UtcNow, query.From, query.To);
        var movements = _db.StockMovements.AsNoTracking().Where(m => m.Source == MovementSource.Wastage && m.OccurredAt >= from);
        if (to is { } end)
        {
            movements = movements.Where(m => m.OccurredAt < end);
        }

        if (itemType is { } type)
        {
            movements = movements.Where(m => _db.StockItems.Any(i => i.Id == m.StockItemId && i.ItemType == type));
        }

        if (reason is { } wanted)
        {
            movements = movements.Where(m => _db.StockAdjustments.Any(a => a.Id == m.SourceId && a.WastageReason == wanted));
        }

        var total = await movements.LongCountAsync(cancellationToken);
        var rows = await movements.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);

        var itemIds = rows.Select(m => m.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var types = items.ToDictionary(i => i.Id, i => i.ItemType);
        var adjustmentIds = rows.Select(m => m.SourceId!.Value).Distinct().ToList();
        var reasons = await _db.StockAdjustments.AsNoTracking().Where(a => adjustmentIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.WastageReason, cancellationToken);
        var numbers = await HoldingNumbers.ReadAsync(_db, [.. rows.Select(m => m.HoldingId)], cancellationToken);
        var userIds = rows.Where(m => m.CreatedBy != null).Select(m => m.CreatedBy!.Value).Distinct().ToList();
        var names = await _db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        List<WastageEntryDto> entries = [.. rows.Select(m => new WastageEntryDto(
            m.Id, m.OccurredAt, types[m.StockItemId], infos[m.StockItemId].Name, reasons[m.SourceId!.Value]!.Value, -m.QtyDelta, infos[m.StockItemId].UnitCode,
            decimal.Round(-m.QtyDelta * (m.UnitCost ?? 0), 2))
        {
            AdjustmentId = m.SourceId,
            UnitCost = m.UnitCost,
            HoldingNumber = numbers.GetValueOrDefault(m.HoldingId),
            Note = m.Reason,
            RecordedByName = m.CreatedBy is { } by ? names.GetValueOrDefault(by) : null,
        })];
        return PageResult<WastageEntryDto>.From(entries, page, total);
    }
}

/// <summary>The batch and lot numbers of holding ids.</summary>
internal static class HoldingNumbers
{
    public static async Task<Dictionary<Guid, string>> ReadAsync(IAppDbContext db, IReadOnlyCollection<Guid> holdingIds, CancellationToken cancellationToken)
    {
        var numbers = await db.InventoryLots.AsNoTracking().Where(l => holdingIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Number, cancellationToken);
        foreach (var batch in await db.StockBatches.AsNoTracking().Where(b => holdingIds.Contains(b.Id)).Select(b => new { b.Id, b.Number }).ToListAsync(cancellationToken))
        {
            numbers[batch.Id] = batch.Number;
        }

        return numbers;
    }
}
