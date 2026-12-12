using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>Minimum stock and reorder quantity of an item (TS-019 step 1). No quantity on hand changes here.</summary>
public sealed class StockThresholdService
{
    private readonly IAppDbContext _db;
    private readonly StockQueryService _query;

    public StockThresholdService(IAppDbContext db, StockQueryService query)
    {
        _db = db;
        _query = query;
    }

    public async Task<StockItemSummaryDto> SetAsync(Guid stockItemId, StockThresholdsUpdate request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await _db.StockItems.FirstOrDefaultAsync(i => i.Id == stockItemId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(item, request.Version);
        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        Ensure(request.MinStockQty, info, "minStockQty");
        Ensure(request.ReorderQty, info, "reorderQty");
        item.MinStockQty = request.MinStockQty;
        item.ReorderQty = request.ReorderQty;
        await _db.SaveChangesAsync(cancellationToken);
        return (await _query.SummariesAsync([item], cancellationToken))[0];
    }

    private static void Ensure(decimal quantity, StockItemInfo info, string field)
    {
        if (!StockRules.HasAtMost(quantity, info.UnitDecimals))
        {
            throw new ValidationFailedException(field, $"Use at most {info.UnitDecimals} decimals ({info.UnitCode}).");
        }
    }
}
