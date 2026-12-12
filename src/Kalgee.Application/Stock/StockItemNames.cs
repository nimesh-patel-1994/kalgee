using Kalgee.Application.Common;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>What the master of a stock item says about it: name, code (SKU) and unit.</summary>
public sealed record StockItemInfo(string Name, string? Code, string UnitCode, int UnitDecimals);

/// <summary>The names of stock items, read from their masters in one query per table (TS-017.Q2 join).</summary>
internal static class StockItemNames
{
    public static async Task<Dictionary<Guid, StockItemInfo>> ReadAsync(IAppDbContext db, IReadOnlyCollection<StockItem> items, CancellationToken cancellationToken)
    {
        List<Guid> RefsOf(StockItemType type) => [.. items.Where(i => i.ItemType == type).Select(i => i.RefId).Distinct()];
        var productIds = RefsOf(StockItemType.FinishedGood);
        var materialIds = RefsOf(StockItemType.RawMaterial);
        var packingIds = RefsOf(StockItemType.Packing);
        var labelIds = RefsOf(StockItemType.Label);
        var unitIds = items.Select(i => i.UnitId).Distinct().ToList();

        // Ids are unique across the tables, so one dictionary holds every master.
        var masters = new Dictionary<Guid, (string Name, string? Code)>();
        foreach (var p in await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Sku }).ToListAsync(cancellationToken))
        {
            masters[p.Id] = (p.Name, p.Sku);
        }

        foreach (var r in await db.RawMaterials.AsNoTracking().Where(r => materialIds.Contains(r.Id)).Select(r => new { r.Id, r.Name, r.Code }).ToListAsync(cancellationToken))
        {
            masters[r.Id] = (r.Name, r.Code);
        }

        foreach (var p in await db.PackingItems.AsNoTracking().Where(p => packingIds.Contains(p.Id)).Select(p => new { p.Id, p.Name }).ToListAsync(cancellationToken))
        {
            masters[p.Id] = (p.Name, null);
        }

        foreach (var l in await db.Labels.AsNoTracking().Where(l => labelIds.Contains(l.Id)).Select(l => new { l.Id, l.Name }).ToListAsync(cancellationToken))
        {
            masters[l.Id] = (l.Name, null);
        }

        var units = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => (u.Code, u.Decimals), cancellationToken);
        return items.DistinctBy(i => i.Id).ToDictionary(
            i => i.Id,
            i =>
            {
                var unit = units[i.UnitId];
                var (name, code) = masters.TryGetValue(i.RefId, out var master) ? master : (string.Empty, null);
                return new StockItemInfo(name, code, unit.Code, unit.Decimals);
            });
    }

    public static async Task<StockItemInfo> ReadAsync(IAppDbContext db, StockItem item, CancellationToken cancellationToken) =>
        (await ReadAsync(db, [item], cancellationToken))[item.Id];
}
