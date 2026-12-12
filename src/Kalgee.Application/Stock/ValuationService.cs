using Kalgee.Application.Common;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// Stock value at cost and, for finished goods, at the batches' selling price (TS-019 step 5, TS-019.Q3). A batch made without a selling
/// price took the product's, so every batch has one. Items without stock are not listed.
/// </summary>
public sealed class ValuationService
{
    private readonly IAppDbContext _db;

    public ValuationService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<StockValuationDto> GetAsync(int? page, int? pageSize, string? itemType, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var type = ContractEnums.Parse<StockItemType>(itemType, "itemType");
        var batches = await _db.StockBatches.AsNoTracking().Where(b => b.QtyOnHand > 0)
            .GroupBy(b => b.StockItemId)
            .Select(g => new { Id = g.Key, Cost = g.Sum(b => b.QtyOnHand * b.UnitCost), Selling = g.Sum(b => b.QtyOnHand * b.SellingPrice) })
            .ToListAsync(cancellationToken);
        var lots = await _db.InventoryLots.AsNoTracking().Where(l => l.QtyOnHand > 0)
            .GroupBy(l => l.StockItemId)
            .Select(g => new { Id = g.Key, Cost = g.Sum(l => l.QtyOnHand * l.UnitCost) })
            .ToListAsync(cancellationToken);
        var values = batches.Select(b => (b.Id, b.Cost, Selling: (decimal?)b.Selling))
            .Concat(lots.Select(l => (l.Id, l.Cost, Selling: (decimal?)null)))
            .ToDictionary(v => v.Id);

        // shortcut(BE-060): the items with stock are valued, sorted by name and paged in memory; upgrade to a SQL join per type when a
        // company has more than a few thousand items with stock.
        var ids = values.Keys.ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => ids.Contains(i.Id) && (type == null || i.ItemType == type)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var rows = items
            .Select(i => new ValuationItemDto(i.Id, i.ItemType, infos[i.Id].Name, i.OnHandQty, infos[i.Id].UnitCode, Money(values[i.Id].Cost))
            {
                ValueAtSelling = values[i.Id].Selling is { } selling ? Money(selling) : null,
            })
            .OrderBy(r => r.ItemType).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.StockItemId)
            .ToList();
        var totals = rows.GroupBy(r => r.ItemType)
            .Select(g => new ValuationTotalDto(g.Key, g.Sum(r => r.ValueAtCost))
            {
                ValueAtSelling = g.Key == StockItemType.FinishedGood ? g.Sum(r => r.ValueAtSelling ?? 0) : null,
            })
            .ToList();
        var envelope = PageResult<ValuationItemDto>.From([.. rows.Skip(request.Skip).Take(request.PageSize)], request, rows.Count);
        return new StockValuationDto(
            totals, totals.Sum(t => t.ValueAtCost), envelope.Items, envelope.Page, envelope.PageSize, envelope.TotalCount, envelope.HasNextPage)
        {
            TotalAtSelling = type is null or StockItemType.FinishedGood ? totals.Sum(t => t.ValueAtSelling ?? 0) : null,
        };
    }

    private static decimal Money(decimal value) => decimal.Round(value, 2);
}
