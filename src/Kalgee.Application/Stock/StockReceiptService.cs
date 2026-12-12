using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Stock;

/// <summary>
/// Manual stock-in of raw material, packing or labels (TS-018 step 4): each line a new priced lot with its price history row. Finished
/// goods are refused (422 <c>item-type-not-allowed</c>). The key is completed in the posting transaction.
/// </summary>
public sealed class StockReceiptService
{
    private readonly IAppDbContext _db;
    private readonly StockPostingService _posting;
    private readonly StockQueryService _query;
    private readonly IIdempotencyContext _idempotency;
    private readonly IPriceHistoryWriter _prices;

    public StockReceiptService(IAppDbContext db, StockPostingService posting, StockQueryService query, IIdempotencyContext idempotency, IPriceHistoryWriter prices)
    {
        _db = db;
        _posting = posting;
        _query = query;
        _idempotency = idempotency;
        _prices = prices;
    }

    public async Task<StockPostingResultDto> PostAsync(StockReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.StockItemId, cancellationToken) ?? throw new NotFoundException();
        if (item.ItemType == StockItemType.FinishedGood)
        {
            throw new BusinessRuleException(StockProblemCodes.ItemTypeNotAllowed, "Stock-in is for raw materials, packing items and labels.");
        }

        var info = await StockItemNames.ReadAsync(_db, item, cancellationToken);
        var lines = new List<StockLine>();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            lines.Add(new ReceiveLine(item.Id, await NewHoldings.ResolveAsync(_db, item, info, request.Lines[i], $"lines[{i}]", cancellationToken)));
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var posted = await _posting.PostAsync(new StockPostingRequest(MovementSource.StockIn, lines), cancellationToken);
        foreach (var movement in posted.Movements)
        {
            _prices.Add((InventoryLot)posted.Holdings[movement.HoldingId], movement.QtyDelta, PriceSource.StockIn);
        }

        await _db.SaveChangesAsync(cancellationToken);
        var result = await _query.PostingResultAsync(item.Id, posted, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, result, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
