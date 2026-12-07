namespace Kalgee.Domain.Stock;

/// <summary>
/// The one place where stock quantities change (SD-106, BE-REV-028): each call moves one holding and the item's on hand together and
/// returns the ledger row with the balance after it, so per item on hand = Σ deltas and per holding quantity = Σ its deltas
/// (REQ-024 AC 2). The caller (<c>StockPostingService</c>) holds the item lock and saves the rows in one transaction.
/// </summary>
public sealed class StockPosting
{
    private readonly MovementSource _source;
    private readonly DateTimeOffset _occurredAt;
    private readonly Guid? _userId;
    private readonly string? _reason;
    private readonly string? _sourceType;
    private readonly Guid? _sourceId;

    public StockPosting(MovementSource source, DateTimeOffset occurredAt, Guid? userId, string? reason, string? sourceType, Guid? sourceId)
    {
        _source = source;
        _occurredAt = occurredAt;
        _userId = userId;
        _reason = reason;
        _sourceType = sourceType;
        _sourceId = sourceId;
    }

    /// <summary>A new holding comes in with <paramref name="quantity"/> (opening stock, stock-in).</summary>
    public StockMovement Receive(StockItem item, StockHolding holding, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(holding);
        if (holding.QtyOnHand != 0)
        {
            throw new InvalidOperationException("Only a new holding is received.");
        }

        if (holding is InventoryLot lot)
        {
            lot.QtyReceived = quantity;
        }

        return Move(item, holding, quantity);
    }

    /// <summary>An existing holding goes up (an adjustment that adds).</summary>
    public StockMovement Increase(StockItem item, StockHolding holding, decimal quantity) => Move(item, holding, quantity);

    /// <summary>A holding goes down by an allocated quantity; the database CHECK refuses a negative result as a last line.</summary>
    public StockMovement Decrease(StockItem item, StockHolding holding, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(holding);
        if (quantity > holding.QtyOnHand)
        {
            throw new InvalidOperationException("A holding cannot go below zero.");
        }

        return Move(item, holding, -quantity);
    }

    private StockMovement Move(StockItem item, StockHolding holding, decimal delta)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(holding);
        if (delta == 0 || holding.StockItemId != item.Id)
        {
            throw new InvalidOperationException("A movement changes a holding of its own item by a quantity other than 0.");
        }

        holding.QtyOnHand += delta;
        item.OnHandQty += delta;
        return new StockMovement
        {
            StockItemId = item.Id,
            InventoryLotId = holding is InventoryLot ? holding.Id : null,
            StockBatchId = holding is StockBatch ? holding.Id : null,
            Source = _source,
            QtyDelta = delta,
            UnitCost = holding.UnitCost,
            BalanceAfter = item.OnHandQty,
            Reason = _reason,
            SourceType = _sourceType,
            SourceId = _sourceId,
            OccurredAt = _occurredAt,
            CreatedBy = _userId,
        };
    }
}
