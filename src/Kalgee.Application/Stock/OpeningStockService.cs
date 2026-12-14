using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>Writes the price history of a new lot (TS-018 step 4).</summary>
public interface IPriceHistoryWriter
{
    void Add(InventoryLot lot, decimal quantity, PriceSource source);

    /// <summary>The net rate of a purchase bill line (TS-027): a lot has its id, a batch none.</summary>
    void AddPurchase(Guid stockItemId, Guid? inventoryLotId, decimal unitPrice, decimal quantity, Guid supplierId);
}

/// <summary>
/// Opening stock of one item (TS-017 MS-1.4 step 4): each line a new batch or lot with source <c>opening</c>, allowed until the item's
/// first movement that is not an opening (422 <c>opening-stock-closed</c>, OQ-45). The key is completed in the posting transaction.
/// </summary>
public sealed class OpeningStockService
{
    private readonly IAppDbContext _db;
    private readonly StockPostingService _posting;
    private readonly StockQueryService _query;
    private readonly IIdempotencyContext _idempotency;
    private readonly IPriceHistoryWriter _prices;

    public OpeningStockService(IAppDbContext db, StockPostingService posting, StockQueryService query, IIdempotencyContext idempotency, IPriceHistoryWriter prices)
    {
        _db = db;
        _posting = posting;
        _query = query;
        _idempotency = idempotency;
        _prices = prices;
    }

    public async Task<StockPostingResultDto> PostAsync(OpeningStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.StockItemId, cancellationToken) ?? throw new NotFoundException();
        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        var lines = new List<StockLine>();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            lines.Add(new ReceiveLine(item.Id, await NewHoldings.ResolveAsync(_db, item, info, request.Lines[i], $"lines[{i}]", cancellationToken)));
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _posting.LockAsync([item.Id], cancellationToken);
        if (await _db.StockMovements.AnyAsync(m => m.StockItemId == item.Id && m.Source != MovementSource.Opening, cancellationToken))
        {
            throw new BusinessRuleException(StockProblemCodes.OpeningStockClosed, "Opening stock can no longer be entered: the item has other movements.");
        }

        var posted = await _posting.PostAsync(new StockPostingRequest(MovementSource.Opening, lines), cancellationToken);
        foreach (var movement in posted.Movements)
        {
            if (posted.Holdings[movement.HoldingId] is InventoryLot lot)
            {
                _prices.Add(lot, movement.QtyDelta, PriceSource.Opening);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        var result = await _query.PostingResultAsync(item.Id, posted, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, result, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
