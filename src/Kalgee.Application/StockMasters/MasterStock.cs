using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Products;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.StockMasters;

/// <summary>What a master shows of its stock row.</summary>
internal sealed record MasterStockInfo(Guid StockItemId, decimal OnHandQty, bool UnitLocked);

/// <summary>What the three masters held in lots share: their stock row, the unit lock and the unit codes.</summary>
internal static class MasterStock
{
    public static void Add(IAppDbContext db, StockItemType type, Guid refId, Guid unitId) =>
        db.StockItems.Add(new StockItem { ItemType = type, RefId = refId, UnitId = unitId, HoldingKind = HoldingKind.Lot });

    /// <summary>The stock rows of these masters; the unit is locked once the ledger has a row.</summary>
    public static async Task<Dictionary<Guid, MasterStockInfo>> ReadAsync(IAppDbContext db, StockItemType type, IReadOnlyCollection<Guid> refIds, CancellationToken cancellationToken) =>
        await db.StockItems.AsNoTracking().Where(i => i.ItemType == type && refIds.Contains(i.RefId))
            .Select(i => new { i.RefId, i.Id, i.OnHandQty, Locked = db.StockMovements.Any(m => m.StockItemId == i.Id) })
            .ToDictionaryAsync(i => i.RefId, i => new MasterStockInfo(i.Id, i.OnHandQty, i.Locked), cancellationToken);

    public static async Task<Dictionary<Guid, string>> UnitCodesAsync(IAppDbContext db, IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Code, cancellationToken);

    /// <summary>The company's own unit, else 404.</summary>
    public static async Task EnsureUnitAsync(IAppDbContext db, Guid unitId, CancellationToken cancellationToken)
    {
        if (!await db.Units.AnyAsync(u => u.Id == unitId, cancellationToken))
        {
            throw new NotFoundException();
        }
    }

    /// <summary>Keeps the stock row's unit in step with the master; 422 <c>unit-locked</c> once the item has moved.</summary>
    public static async Task ChangeUnitAsync(IAppDbContext db, StockItemType type, Guid refId, Guid unitId, CancellationToken cancellationToken)
    {
        var item = await db.StockItems.FirstAsync(i => i.ItemType == type && i.RefId == refId, cancellationToken);
        if (item.UnitId == unitId)
        {
            return;
        }

        if (await db.StockMovements.AnyAsync(m => m.StockItemId == item.Id, cancellationToken))
        {
            throw new BusinessRuleException(ProductProblemCodes.UnitLocked, "The unit cannot change once the item has had stock movements.");
        }

        item.UnitId = unitId;
    }

    /// <summary>Saves; a unique index lost to a parallel request answers as the check before the write does.</summary>
    public static async Task SaveAsync(IAppDbContext db, Func<Task> throwIfTaken, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            await throwIfTaken();
            throw;
        }
    }
}
