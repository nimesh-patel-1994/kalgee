using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// Stock reads (TS-017 MS-1.4 step 7): on hand per item and per batch or lot, the ledger and the FEFO preview. No locks (MVCC); the
/// posting decides.
/// </summary>
public sealed class StockQueryService
{
    /// <summary>The properties of <c>StockItemSummary</c> a client may ask for with <c>fields</c>; <c>id</c> is always there.</summary>
    private static readonly Dictionary<string, Func<StockItemSummaryDto, object?>> SummaryFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["itemType"] = s => s.ItemType,
        ["refId"] = s => s.RefId,
        ["name"] = s => s.Name,
        ["code"] = s => s.Code,
        ["unitCode"] = s => s.UnitCode,
        ["unitDecimals"] = s => s.UnitDecimals,
        ["holdingKind"] = s => s.HoldingKind,
        ["onHandQty"] = s => s.OnHandQty,
        ["minStockQty"] = s => s.MinStockQty,
        ["reorderQty"] = s => s.ReorderQty,
        ["belowMinimum"] = s => s.BelowMinimum,
        ["nearestExpiry"] = s => s.NearestExpiry,
        ["holdingCount"] = s => s.HoldingCount,
        ["version"] = s => s.Version,
    };

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public StockQueryService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    /// <summary>TS-017.Q2: the items of one type with their master's name; at a few hundred rows per type the page is cut in memory.</summary>
    public async Task<PageResult<object>> ListAsync(StockItemQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var itemType = ContractEnums.Parse<StockItemType>(query.ItemType, "itemType") ?? throw new ValidationFailedException("itemType", "itemType is required.");
        var page = PageRequest.Create(query.Page, query.PageSize);
        var fields = ParseFields(query.Fields);
        var term = SearchTerm.Parse(query.Q);
        // shortcut(BE-055): every item of the type is loaded and searched, sorted and paged in memory, because the name lives in each
        // type's master (products now, raw materials, packing items and labels in WB-1.4.3); upgrade to a SQL join per type when those
        // masters exist or a company passes about 2,000 items of one type.
        var items = await _db.StockItems.AsNoTracking().Where(i => i.ItemType == itemType).ToListAsync(cancellationToken);
        var summaries = await SummariesAsync(items, cancellationToken);
        IEnumerable<StockItemSummaryDto> rows = summaries;
        if (term is not null)
        {
            rows = rows.Where(s => s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || (s.Code?.StartsWith(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (query.BelowMinimum is { } below)
        {
            rows = rows.Where(s => s.BelowMinimum == below);
        }

        rows = (query.Sort?.Trim() ?? "name") switch
        {
            "name" => rows.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id),
            "onHandQty" => rows.OrderBy(s => s.OnHandQty).ThenBy(s => s.Id),
            "-onHandQty" => rows.OrderByDescending(s => s.OnHandQty).ThenBy(s => s.Id),
            "nearestExpiry" => rows.OrderBy(s => s.NearestExpiry is null).ThenBy(s => s.NearestExpiry).ThenBy(s => s.Id),
            _ => throw new ValidationFailedException("sort", "sort must be one of: name, onHandQty, -onHandQty, nearestExpiry."),
        };
        var matching = rows.ToList();
        var pageRows = matching.Skip(page.Skip).Take(page.PageSize);
        IReadOnlyList<object> result = fields is null ? [.. pageRows] : [.. pageRows.Select(s => Pick(s, fields))];
        return PageResult<object>.From(result, page, matching.Count);
    }

    /// <summary>The item and its holdings in FEFO order (REQ-032 AC 2); empty ones only when asked.</summary>
    public async Task<StockItemDetailDto> GetAsync(Guid stockItemId, bool includeEmpty, CancellationToken cancellationToken)
    {
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == stockItemId, cancellationToken) ?? throw new NotFoundException();
        var summary = (await SummariesAsync([item], cancellationToken))[0];
        var today = await CompanyCalendar.TodayAsync(_db, _request.CompanyId!.Value, _clock.UtcNow, cancellationToken);
        List<StockHoldingDto> holdings;
        if (item.HoldingKind == HoldingKind.Batch)
        {
            var batches = await _db.StockBatches.AsNoTracking().Where(b => b.StockItemId == item.Id && (includeEmpty || b.QtyOnHand > 0)).ToListAsync(cancellationToken);
            holdings = [.. Fefo(batches).Select(b => ToDto(b, today) with { SellingPrice = ((StockBatch)b).SellingPrice, Mrp = ((StockBatch)b).Mrp, ManufacturedOn = ((StockBatch)b).ManufacturedOn })];
        }
        else
        {
            var lots = await _db.InventoryLots.AsNoTracking().Where(l => l.StockItemId == item.Id && (includeEmpty || l.QtyOnHand > 0)).ToListAsync(cancellationToken);
            var supplierIds = lots.Where(l => l.SupplierId != null).Select(l => l.SupplierId!.Value).Distinct().ToList();
            var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
            holdings = [.. Fefo(lots).Select(l =>
            {
                var supplierId = ((InventoryLot)l).SupplierId;
                return ToDto(l, today) with { SupplierId = supplierId, SupplierName = supplierId is { } id ? suppliers.GetValueOrDefault(id) : null };
            })];
        }

        return StockItemDetailDto.From(summary, holdings);
    }

    /// <summary>TS-017.Q3: the ledger of an item, newest first, in a date range of at most 366 days.</summary>
    public async Task<PageResult<StockMovementDto>> MovementsAsync(Guid stockItemId, StockMovementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var source = ContractEnums.Parse<MovementSource>(query.Source, "source");
        var (from, to) = AuditQueryService.Range(_clock.UtcNow, query.From, query.To);
        if (!await _db.StockItems.AnyAsync(i => i.Id == stockItemId, cancellationToken))
        {
            throw new NotFoundException();
        }

        var movements = _db.StockMovements.AsNoTracking().Where(m => m.StockItemId == stockItemId && m.OccurredAt >= from);
        if (to is { } end)
        {
            movements = movements.Where(m => m.OccurredAt < end);
        }

        if (source is { } wanted)
        {
            movements = movements.Where(m => m.Source == wanted);
        }

        var total = await movements.LongCountAsync(cancellationToken);
        var rows = await movements.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return PageResult<StockMovementDto>.From(await ToDtosAsync(rows, cancellationToken), page, total);
    }

    /// <summary>The <see cref="FefoAllocator"/> result for a quantity, without a lock (the posting decides).</summary>
    public async Task<AllocationPreviewDto> PreviewAsync(Guid stockItemId, decimal quantity, Guid? holdingId, CancellationToken cancellationToken)
    {
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == stockItemId, cancellationToken) ?? throw new NotFoundException();
        NewHoldings.EnsureQuantity(quantity, await StockItemNames.ReadAsync(_db, item, cancellationToken), "quantity");
        if (holdingId is { } pinned && await StockPostingService.FindHoldingAsync(_db, item, pinned, tracked: false, cancellationToken) is null)
        {
            throw new NotFoundException();
        }

        var held = await StockPostingService.AvailableHoldingsAsync(_db, item, tracked: false, cancellationToken);
        var allocation = FefoAllocator.Allocate(held.Select(h => h.ToFefo()), quantity, holdingId);
        var byId = held.ToDictionary(h => h.Id);
        var lines = allocation.Lines
            .Select(l => new AllocationPreviewLineDto(l.HoldingId, byId[l.HoldingId].Number, l.Quantity, byId[l.HoldingId].UnitCost) { ExpiryDate = byId[l.HoldingId].ExpiryDate })
            .ToList();
        return new AllocationPreviewDto(item.Id, quantity, allocation.Available, allocation.Sufficient, lines)
        {
            Value = allocation.Sufficient ? decimal.Round(lines.Sum(l => l.Quantity * l.UnitCost), 2) : null,
        };
    }

    /// <summary>The answer of a posting: the item's on hand now and the movements it made.</summary>
    internal async Task<StockPostingResultDto> PostingResultAsync(Guid stockItemId, PostedStock posted, CancellationToken cancellationToken) =>
        new(stockItemId, posted.Items[stockItemId].OnHandQty, await ToDtosAsync([.. posted.Movements.Where(m => m.StockItemId == stockItemId)], cancellationToken));

    private static IEnumerable<StockHolding> Fefo(IEnumerable<StockHolding> holdings) =>
        holdings.OrderBy(h => h.ToFefo(), FefoAllocator.Order);

    private static StockHoldingDto ToDto(StockHolding h, DateOnly today) =>
        new(h.Id, h.Kind, h.Number, h.QtyOnHand, h.UnitCost, h.ReceivedAt, h.Status)
        {
            ExpiryDate = h.ExpiryDate,
            DaysToExpiry = h.ExpiryDate is { } expiry ? expiry.DayNumber - today.DayNumber : null,
        };

    /// <summary>Movements with their holding numbers and the names of who made them, one query per table.</summary>
    private async Task<List<StockMovementDto>> ToDtosAsync(IReadOnlyList<StockMovement> rows, CancellationToken cancellationToken)
    {
        var lotIds = rows.Where(m => m.InventoryLotId != null).Select(m => m.InventoryLotId!.Value).Distinct().ToList();
        var batchIds = rows.Where(m => m.StockBatchId != null).Select(m => m.StockBatchId!.Value).Distinct().ToList();
        var userIds = rows.Where(m => m.CreatedBy != null).Select(m => m.CreatedBy!.Value).Distinct().ToList();
        var numbers = await _db.InventoryLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Number, cancellationToken);
        foreach (var batch in await _db.StockBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).Select(b => new { b.Id, b.Number }).ToListAsync(cancellationToken))
        {
            numbers[batch.Id] = batch.Number;
        }

        // Company users only: the Super Admin acting through 'login as' is not a user of the company and shows no name.
        var names = await _db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        return [.. rows.Select(m => new StockMovementDto(m.Id, m.OccurredAt, m.Source, m.QtyDelta, m.BalanceAfter, m.HoldingId, numbers[m.HoldingId])
        {
            UnitCost = m.UnitCost,
            Reason = m.Reason,
            SourceType = m.SourceType,
            SourceId = m.SourceId,
            CreatedByName = m.CreatedBy is { } id ? names.GetValueOrDefault(id) : null,
        })];
    }

    private async Task<List<StockItemSummaryDto>> SummariesAsync(IReadOnlyList<StockItem> items, CancellationToken cancellationToken)
    {
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var ids = items.Select(i => i.Id).ToList();
        // Holdings with stock per item: how many, and the nearest expiry (served by the FEFO indexes).
        var batches = await _db.StockBatches.AsNoTracking().Where(b => ids.Contains(b.StockItemId) && b.QtyOnHand > 0)
            .GroupBy(b => b.StockItemId).Select(g => new { Id = g.Key, Count = g.Count(), Nearest = g.Min(b => b.ExpiryDate) })
            .ToListAsync(cancellationToken);
        var lots = await _db.InventoryLots.AsNoTracking().Where(l => ids.Contains(l.StockItemId) && l.QtyOnHand > 0)
            .GroupBy(l => l.StockItemId).Select(g => new { Id = g.Key, Count = g.Count(), Nearest = g.Min(l => l.ExpiryDate) })
            .ToListAsync(cancellationToken);
        var held = batches.Concat(lots).ToDictionary(h => h.Id);
        return [.. items.Select(i =>
        {
            var info = infos[i.Id];
            var holding = held.GetValueOrDefault(i.Id);
            return new StockItemSummaryDto(
                i.Id, i.ItemType, i.RefId, info.Name, info.UnitCode, info.UnitDecimals, i.HoldingKind, i.OnHandQty, i.MinStockQty, i.ReorderQty,
                i.MinStockQty > 0 && i.OnHandQty < i.MinStockQty, holding?.Count ?? 0, i.Version)
            {
                Code = info.Code,
                NearestExpiry = holding?.Nearest,
            };
        })];
    }

    private static Dictionary<string, object?> Pick(StockItemSummaryDto item, List<string> fields)
    {
        var picked = new Dictionary<string, object?> { ["id"] = item.Id };
        foreach (var field in fields)
        {
            picked[field] = SummaryFields[field](item);
        }

        return picked;
    }

    private static List<string>? ParseFields(string? fields)
    {
        if (string.IsNullOrWhiteSpace(fields))
        {
            return null;
        }

        var names = fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => !f.Equals("id", StringComparison.OrdinalIgnoreCase)).ToList();
        var unknown = names.Where(f => !SummaryFields.ContainsKey(f)).ToList();
        if (unknown.Count > 0)
        {
            throw new ValidationFailedException("fields", $"Unknown field: {string.Join(", ", unknown)}. Allowed: id, {string.Join(", ", SummaryFields.Keys)}.");
        }

        return [.. names.Select(f => SummaryFields.Keys.First(k => k.Equals(f, StringComparison.OrdinalIgnoreCase))).Distinct()];
    }
}
