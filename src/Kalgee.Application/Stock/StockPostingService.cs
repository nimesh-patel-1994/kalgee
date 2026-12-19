using System.Data.Common;
using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kalgee.Application.Stock;

/// <summary>One line of a posting: the stock of one item goes in or out.</summary>
public abstract record StockLine(Guid StockItemId);

/// <summary>A new batch or lot comes in (opening stock, an adjustment with a new holding).</summary>
public sealed record ReceiveLine(Guid StockItemId, NewHolding Holding) : StockLine(StockItemId);

/// <summary>An existing batch or lot goes up at its own cost.</summary>
public sealed record IncreaseLine(Guid StockItemId, Guid HoldingId, decimal Quantity) : StockLine(StockItemId);

/// <summary>Stock goes out by FEFO, or from the one pinned holding.</summary>
public sealed record IssueLine(Guid StockItemId, decimal Quantity, Guid? PinnedHoldingId) : StockLine(StockItemId)
{
    /// <summary>A sale (OQ-70): holdings expired before this day are left out and a pinned expired one is refused.</summary>
    public DateOnly? SellableOn { get; init; }

    /// <summary>The line of the caller's request, sent as <c>lineIndex</c> on a refusal.</summary>
    public int? RequestLine { get; init; }
}

/// <summary>A new holding with every value settled (defaults filled, references checked) by <see cref="NewHoldings"/>.</summary>
public sealed record NewHolding(
    string? Number, decimal Quantity, decimal UnitCost, DateOnly? ManufacturedOn, DateOnly? ExpiryDate, decimal SellingPrice, decimal Mrp, Guid? SupplierId);

public sealed record StockPostingRequest(MovementSource Source, IReadOnlyList<StockLine> Lines)
{
    public string? Reason { get; init; }

    /// <summary>The document behind the posting, for example <c>stock-adjustment</c> and its id.</summary>
    public string? SourceType { get; init; }

    public Guid? SourceId { get; init; }
}

/// <summary>What a posting did: the ledger rows in line order, with the items as they are now.</summary>
public sealed record PostedStock(IReadOnlyList<StockMovement> Movements, IReadOnlyDictionary<Guid, StockItem> Items, IReadOnlyDictionary<Guid, StockHolding> Holdings)
{
    /// <summary>For each movement, the index of the posting line that made it (an issue may take several holdings).</summary>
    public IReadOnlyList<int> LineOfMovement { get; init; } = [];
}

/// <summary>
/// The only writer of stock quantities (SD-106, TS-017): inside the caller's transaction it locks the items in id order (5 s at most),
/// reads their holdings, allocates outbound lines by FEFO, and moves holdings, on hand and ledger together through
/// <see cref="StockPosting"/>. All or nothing: a shortfall on any line throws before anything is written.
/// </summary>
public sealed partial class StockPostingService
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string LockNotAvailable = "55P03";
    private const string Deadlock = "40P01";
    private const string SerializationFailure = "40001";

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly ILogger<StockPostingService> _logger;

    public StockPostingService(IAppDbContext db, RequestContext request, IClock clock, ILogger<StockPostingService> logger)
    {
        _db = db;
        _request = request;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Locks the stock rows (TS-017.Q4) and returns them as they are now. Idempotent inside one transaction, so a caller may lock first
    /// to check a rule under the lock and then post.
    /// </summary>
    public async Task<Dictionary<Guid, StockItem>> LockAsync(IReadOnlyCollection<Guid> stockItemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stockItemIds);
        if (_db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A stock posting needs a transaction.");
        }

        var companyId = _request.CompanyId ?? throw new TenantContextMissingException();
        var ids = stockItemIds.Distinct().Order().ToArray();
        IReadOnlyList<Guid> locked;
        try
        {
            locked = await _db.LockStockItemsAsync(companyId, ids, cancellationToken);
        }
        catch (Exception ex) when (SqlState(ex) is LockNotAvailable or Deadlock or SerializationFailure)
        {
            throw Busy(ex);
        }

        if (locked.Count != ids.Length)
        {
            throw new NotFoundException();
        }

        // Rows read before the lock may be stale; the lock makes the database values final.
        foreach (var entry in _db.ChangeTracker.Entries<StockItem>().Where(e => ids.Contains(e.Entity.Id) && e.State == EntityState.Unchanged).ToList())
        {
            await entry.ReloadAsync(cancellationToken);
        }

        foreach (var entry in _db.ChangeTracker.Entries<StockHolding>().Where(e => ids.Contains(e.Entity.StockItemId) && e.State == EntityState.Unchanged).ToList())
        {
            await entry.ReloadAsync(cancellationToken);
        }

        return await _db.StockItems.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
    }

    /// <summary>
    /// A holding takes the cost a purchase bill settled (TS-027 step 4): under the item lock, the unit cost only, no movement. The
    /// change is audited; the caller saves.
    /// </summary>
    public async Task SetHoldingCostAsync(Guid stockItemId, Guid holdingId, decimal unitCost, CancellationToken cancellationToken)
    {
        var items = await LockAsync([stockItemId], cancellationToken);
        var holding = await HoldingAsync(items[stockItemId], holdingId, cancellationToken) ?? throw new NotFoundException();
        holding.Revalue(unitCost);
    }

    public async Task<PostedStock> PostAsync(StockPostingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = await LockAsync([.. request.Lines.Select(l => l.StockItemId)], cancellationToken);
        var now = _clock.UtcNow;
        var posting = new StockPosting(request.Source, now, _request.UserId, request.Reason, request.SourceType, request.SourceId);
        var numbers = new HoldingNumberGenerator(_db, await CompanyCalendar.TodayAsync(_db, _request.CompanyId!.Value, now, cancellationToken));
        var movements = new List<StockMovement>();
        var holdings = new Dictionary<Guid, StockHolding>();
        var lineOfMovement = new List<int>();

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            var item = items[line.StockItemId];
            switch (line)
            {
                case ReceiveLine receive:
                    var holding = await NewAsync(item, receive.Holding, numbers, now, request, cancellationToken);
                    holdings[holding.Id] = holding;
                    movements.Add(posting.Receive(item, holding, receive.Holding.Quantity));
                    break;
                case IncreaseLine increase:
                    var existing = await HoldingAsync(item, increase.HoldingId, cancellationToken) ?? throw new NotFoundException();
                    holdings[existing.Id] = existing;
                    movements.Add(posting.Increase(item, existing, increase.Quantity));
                    break;
                case IssueLine issue:
                    foreach (var (taken, quantity) in await AllocateAsync(item, issue, cancellationToken))
                    {
                        holdings[taken.Id] = taken;
                        movements.Add(posting.Decrease(item, taken, quantity));
                    }

                    break;
                default:
                    throw new InvalidOperationException($"Unknown stock line {line.GetType().Name}.");
            }

            while (lineOfMovement.Count < movements.Count)
            {
                lineOfMovement.Add(index);
            }
        }

        _db.StockMovements.AddRange(movements);
        await SaveAsync(cancellationToken);
        return new PostedStock(movements, items, holdings) { LineOfMovement = lineOfMovement };
    }

    /// <summary>
    /// TS-017.Q1: the holdings of an item that can be allocated, in the order of the FEFO index (PostgreSQL puts a missing expiry last
    /// in ascending order); <see cref="FefoAllocator"/> decides the order that counts. No lock: the caller decides.
    /// </summary>
    internal static async Task<List<StockHolding>> AvailableHoldingsAsync(IAppDbContext db, StockItem item, bool tracked, CancellationToken cancellationToken)
    {
        if (item.HoldingKind == HoldingKind.Batch)
        {
            var batches = tracked ? db.StockBatches : db.StockBatches.AsNoTracking();
            return [.. await batches.Where(b => b.StockItemId == item.Id && b.QtyOnHand > 0 && b.Status == HoldingStatus.Available)
                .OrderBy(b => b.ExpiryDate).ThenBy(b => b.ReceivedAt).ThenBy(b => b.Id)
                .ToListAsync(cancellationToken)];
        }

        var lots = tracked ? db.InventoryLots : db.InventoryLots.AsNoTracking();
        return [.. await lots.Where(l => l.StockItemId == item.Id && l.QtyOnHand > 0 && l.Status == HoldingStatus.Available)
            .OrderBy(l => l.ExpiryDate).ThenBy(l => l.ReceivedAt).ThenBy(l => l.Id)
            .ToListAsync(cancellationToken)];
    }

    /// <summary>The holding of this item with that id, of any quantity, or null (also for another company's or item's id).</summary>
    internal static async Task<StockHolding?> FindHoldingAsync(IAppDbContext db, StockItem item, Guid holdingId, bool tracked, CancellationToken cancellationToken) =>
        item.HoldingKind == HoldingKind.Batch
            ? await (tracked ? db.StockBatches : db.StockBatches.AsNoTracking()).FirstOrDefaultAsync(b => b.Id == holdingId && b.StockItemId == item.Id, cancellationToken)
            : await (tracked ? db.InventoryLots : db.InventoryLots.AsNoTracking()).FirstOrDefaultAsync(l => l.Id == holdingId && l.StockItemId == item.Id, cancellationToken);

    /// <summary>422 <c>insufficient-stock</c> naming the item, what is available and what was asked (REQ-025 AC 2).</summary>
    internal static BusinessRuleException Insufficient(StockItemInfo info, decimal available, decimal requested, int? requestLine = null)
    {
        var extensions = new Dictionary<string, object>
        {
            ["itemName"] = info.Name,
            ["available"] = available,
            ["requested"] = requested,
            ["unitCode"] = info.UnitCode,
        };
        if (requestLine is { } index)
        {
            extensions["lineIndex"] = index;
        }

        return new BusinessRuleException(
            StockProblemCodes.InsufficientStock,
            string.Create(CultureInfo.InvariantCulture, $"Not enough stock of {info.Name}: {available:0.###} available, {requested:0.###} requested."))
        {
            Extensions = extensions,
        };
    }

    private async Task<StockHolding?> HoldingAsync(StockItem item, Guid holdingId, CancellationToken cancellationToken) =>
        await FindHoldingAsync(_db, item, holdingId, tracked: true, cancellationToken);

    private async Task<List<(StockHolding Holding, decimal Quantity)>> AllocateAsync(StockItem item, IssueLine issue, CancellationToken cancellationToken)
    {
        var held = await AvailableHoldingsAsync(_db, item, tracked: true, cancellationToken);
        if (issue.PinnedHoldingId is { } pinned)
        {
            var holding = held.FirstOrDefault(h => h.Id == pinned) ?? await HoldingAsync(item, pinned, cancellationToken)
                ?? throw new NotFoundException();
            if (issue.SellableOn is { } day && FefoAllocator.IsExpired(holding.ExpiryDate, day))
            {
                throw Expired(holding, issue.RequestLine);
            }
        }

        var allocation = FefoAllocator.Allocate(held.Select(h => h.ToFefo()), issue.Quantity, issue.PinnedHoldingId, issue.SellableOn);
        if (!allocation.Sufficient)
        {
            throw Insufficient(await StockItemNames.ReadAsync(_db, item, cancellationToken), allocation.Available, issue.Quantity, issue.RequestLine);
        }

        return [.. allocation.Lines.Select(l => (held.Single(h => h.Id == l.HoldingId), l.Quantity))];
    }

    private static BusinessRuleException Expired(StockHolding holding, int? requestLine)
    {
        var extensions = new Dictionary<string, object>
        {
            ["batchNumber"] = holding.Number,
            ["expiryDate"] = holding.ExpiryDate!.Value,
        };
        if (requestLine is { } index)
        {
            extensions["lineIndex"] = index;
        }

        return new BusinessRuleException(StockProblemCodes.BatchExpired, $"Batch {holding.Number} has expired and cannot be sold.")
        {
            Extensions = extensions,
        };
    }

    private async Task<StockHolding> NewAsync(
        StockItem item, NewHolding line, HoldingNumberGenerator numbers, DateTimeOffset now, StockPostingRequest request, CancellationToken cancellationToken)
    {
        var number = await numbers.NextAsync(item, line.Number, cancellationToken);
        var sourceType = request.SourceType ?? ContractEnums.NameOf(request.Source);
        StockHolding holding = item.HoldingKind == HoldingKind.Batch
            ? new StockBatch
            {
                StockItemId = item.Id,
                Number = number,
                UnitCost = line.UnitCost,
                ManufacturedOn = line.ManufacturedOn,
                ExpiryDate = line.ExpiryDate,
                SellingPrice = line.SellingPrice,
                Mrp = line.Mrp,
                ReceivedAt = now,
                SourceType = sourceType,
                SourceId = request.SourceId,
            }
            : new InventoryLot
            {
                StockItemId = item.Id,
                Number = number,
                UnitCost = line.UnitCost,
                ExpiryDate = line.ExpiryDate,
                SupplierId = line.SupplierId,
                ReceivedAt = now,
                SourceType = sourceType,
                SourceId = request.SourceId,
            };
        if (holding is StockBatch batch)
        {
            _db.StockBatches.Add(batch);
        }
        else
        {
            _db.InventoryLots.Add((InventoryLot)holding);
        }

        return holding;
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (SqlState(ex) == UniqueViolation)
        {
            // Two postings that gave a new holding the same number: the unique index decides.
            throw HoldingNumberGenerator.Taken();
        }
        catch (DbUpdateException ex) when (SqlState(ex) == CheckViolation)
        {
            // The engine never makes stock negative; a CHECK refusal means something bypassed it.
            LogCheckViolation(ex.GetType().Name);
            throw new ConflictException(StockProblemCodes.InsufficientStock, "The stock changed meanwhile. Reload and try again.");
        }
        catch (DbUpdateException ex) when (SqlState(ex) is LockNotAvailable or Deadlock or SerializationFailure)
        {
            throw Busy(ex);
        }
    }

    private ConflictException Busy(Exception ex)
    {
        if (SqlState(ex) is Deadlock or SerializationFailure)
        {
            LogDeadlock(SqlState(ex)!);
        }

        return new ConflictException(StockProblemCodes.StockBusy, "The item is being changed by another request. Try again.") { RetryAfterSeconds = 1 };
    }

    private static string? SqlState(Exception ex) => (ex as DbException ?? ex.InnerException as DbException)?.SqlState;

    [LoggerMessage(Level = LogLevel.Error, Message = "A stock posting hit a quantity CHECK constraint ({ExceptionType}); the engine was bypassed")]
    private partial void LogCheckViolation(string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "A stock posting failed with database state {SqlState}, which the item lock order should prevent")]
    private partial void LogDeadlock(string sqlState);
}

/// <summary>
/// Batch and lot numbers (TS-017 MS-1.4 step 3): a number entered is unique per item (409 <c>holding-number-taken</c>); left empty it is
/// <c>B-yyMMdd-n</c> or <c>L-yyMMdd-n</c> with the next free n of the company's day. Used under the item lock.
/// </summary>
internal sealed class HoldingNumberGenerator
{
    private readonly IAppDbContext _db;
    private readonly DateOnly _today;
    private readonly HashSet<(Guid Item, string Number)> _used = [];

    public HoldingNumberGenerator(IAppDbContext db, DateOnly today)
    {
        _db = db;
        _today = today;
    }

    public static ConflictException Taken() => new(StockProblemCodes.HoldingNumberTaken, "This item already has a batch or lot with this number.");

    public async Task<string> NextAsync(StockItem item, string? requested, CancellationToken cancellationToken)
    {
        if (requested is not null)
        {
            if (!_used.Add((item.Id, requested)) || (await NumbersAsync(item, requested, exact: true, cancellationToken)).Count > 0)
            {
                throw Taken();
            }

            return requested;
        }

        var prefix = StockRules.AutoNumberPrefix(item.HoldingKind, _today);
        var last = (await NumbersAsync(item, prefix, exact: false, cancellationToken))
            .Concat(_used.Where(u => u.Item == item.Id).Select(u => u.Number))
            .Select(n => n.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(n[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var k) ? k : 0)
            .DefaultIfEmpty(0)
            .Max();
        var number = prefix + (last + 1).ToString(CultureInfo.InvariantCulture);
        _used.Add((item.Id, number));
        return number;
    }

    private async Task<List<string>> NumbersAsync(StockItem item, string value, bool exact, CancellationToken cancellationToken)
    {
        IQueryable<string> numbers = item.HoldingKind == HoldingKind.Batch
            ? _db.StockBatches.Where(b => b.StockItemId == item.Id).Select(b => b.Number)
            : _db.InventoryLots.Where(l => l.StockItemId == item.Id).Select(l => l.Number);
        return await (exact ? numbers.Where(n => n == value) : numbers.Where(n => n.StartsWith(value))).ToListAsync(cancellationToken);
    }
}

/// <summary>Dates of a company: expiry and the holding numbers count in its own timezone.</summary>
internal static class CompanyCalendar
{
    public static async Task<TimeZoneInfo> ZoneAsync(IAppDbContext db, Guid companyId, CancellationToken cancellationToken)
    {
        var timezone = await db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => c.Timezone).FirstAsync(cancellationToken);
        return TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var found) ? found : TimeZoneInfo.Utc;
    }

    public static async Task<DateOnly> TodayAsync(IAppDbContext db, Guid companyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var timezone = await db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => c.Timezone).FirstAsync(cancellationToken);
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var found) ? found : TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }
}
