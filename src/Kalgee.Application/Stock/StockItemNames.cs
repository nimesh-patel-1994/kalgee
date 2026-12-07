using Kalgee.Application.Common;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>What the master of a stock item says about it: name, code (SKU) and unit.</summary>
public sealed record StockItemInfo(string Name, string? Code, string UnitCode, int UnitDecimals);

/// <summary>
/// The names of stock items, read from their masters in one query per table (TS-017.Q2 join).
/// shortcut(BE-055): only finished goods have a master before WB-1.4.3, so other item types show an empty name; upgrade there by
/// adding the raw material, packing and label masters to <see cref="ReadAsync"/>.
/// </summary>
internal static class StockItemNames
{
    public static async Task<Dictionary<Guid, StockItemInfo>> ReadAsync(IAppDbContext db, IReadOnlyCollection<StockItem> items, CancellationToken cancellationToken)
    {
        var productIds = items.Where(i => i.ItemType == StockItemType.FinishedGood).Select(i => i.RefId).Distinct().ToList();
        var unitIds = items.Select(i => i.UnitId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.Name, p.Sku), cancellationToken);
        var units = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => (u.Code, u.Decimals), cancellationToken);
        return items.DistinctBy(i => i.Id).ToDictionary(
            i => i.Id,
            i =>
            {
                var unit = units[i.UnitId];
                return i.ItemType == StockItemType.FinishedGood && products.TryGetValue(i.RefId, out var product)
                    ? new StockItemInfo(product.Name, product.Sku, unit.Code, unit.Decimals)
                    : new StockItemInfo(string.Empty, null, unit.Code, unit.Decimals);
            });
    }

    public static async Task<StockItemInfo> ReadAsync(IAppDbContext db, StockItem item, CancellationToken cancellationToken) =>
        (await ReadAsync(db, [item], cancellationToken))[item.Id];
}
