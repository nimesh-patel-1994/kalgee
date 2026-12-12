using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>The batch-wise expiry view (TS-019 step 4, TS-019.Q5): holdings with stock, by expiry date then item name.</summary>
public sealed class ExpiryQueryService
{
    private const int DefaultDays = 30;
    private const int MaxDays = 366;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public ExpiryQueryService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    public async Task<PageResult<ExpiryEntryDto>> ListAsync(
        int? page, int? pageSize, int? withinDays, bool? includeExpired, string? itemType, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var type = ContractEnums.Parse<StockItemType>(itemType, "itemType");
        var days = withinDays ?? DefaultDays;
        if (days is < 1 or > MaxDays)
        {
            throw new ValidationFailedException("withinDays", $"withinDays must be between 1 and {MaxDays}.");
        }

        var today = await CompanyCalendar.TodayAsync(_db, _request.CompanyId!.Value, _clock.UtcNow, cancellationToken);
        var last = today.AddDays(days);
        var first = (includeExpired ?? true) ? DateOnly.MinValue : today;
        // shortcut(BE-060): every matching holding is read, then sorted by name and paged in memory; upgrade to a SQL join when a company
        // has more than a few thousand holdings with an expiry date in the window.
        List<StockHolding> holdings =
        [
            .. await _db.StockBatches.AsNoTracking().Where(b => b.QtyOnHand > 0 && b.ExpiryDate >= first && b.ExpiryDate <= last).ToListAsync(cancellationToken),
            .. await _db.InventoryLots.AsNoTracking().Where(l => l.QtyOnHand > 0 && l.ExpiryDate >= first && l.ExpiryDate <= last).ToListAsync(cancellationToken),
        ];
        var itemIds = holdings.Select(h => h.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id) && (type == null || i.ItemType == type)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var types = items.ToDictionary(i => i.Id, i => i.ItemType);

        var entries = holdings.Where(h => types.ContainsKey(h.StockItemId))
            .Select(h => new ExpiryEntryDto(
                h.Id, h.StockItemId, types[h.StockItemId], infos[h.StockItemId].Name, h.Number, h.QtyOnHand, infos[h.StockItemId].UnitCode,
                h.ExpiryDate!.Value, h.ExpiryDate.Value.DayNumber - today.DayNumber, decimal.Round(h.QtyOnHand * h.UnitCost, 2)))
            .OrderBy(e => e.ExpiryDate).ThenBy(e => e.ItemName, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Number, StringComparer.Ordinal).ThenBy(e => e.HoldingId)
            .ToList();
        return PageResult<ExpiryEntryDto>.From([.. entries.Skip(request.Skip).Take(request.PageSize)], request, entries.Count);
    }
}
