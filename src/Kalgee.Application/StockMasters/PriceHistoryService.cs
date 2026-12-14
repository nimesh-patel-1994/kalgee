using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.StockMasters;

/// <summary>Writes the price of every new lot and reads a raw material's history (TS-018 steps 4 and 5).</summary>
public sealed class PriceHistoryService : IPriceHistoryWriter
{
    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public PriceHistoryService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    private int _lines;

    /// <summary>Added to the context; the posting's save and transaction decide whether it exists.</summary>
    public void Add(InventoryLot lot, decimal quantity, PriceSource source)
    {
        ArgumentNullException.ThrowIfNull(lot);
        _db.PriceHistory.Add(new PriceHistoryEntry
        {
            StockItemId = lot.StockItemId,
            InventoryLotId = lot.Id,
            Source = source,
            UnitPrice = lot.UnitCost,
            Quantity = quantity,
            SupplierId = lot.SupplierId,
            // Lines of one posting share a received time: a microsecond apart, so the last line is the latest price.
            EffectiveAt = lot.ReceivedAt.AddTicks(_lines++ * TimeSpan.TicksPerMicrosecond),
            CreatedAt = lot.ReceivedAt,
            CreatedBy = _request.UserId,
        });
    }

    public void AddPurchase(Guid stockItemId, Guid? inventoryLotId, decimal unitPrice, decimal quantity, Guid supplierId)
    {
        var now = _clock.UtcNow;
        _db.PriceHistory.Add(new PriceHistoryEntry
        {
            StockItemId = stockItemId,
            InventoryLotId = inventoryLotId,
            Source = PriceSource.Purchase,
            UnitPrice = unitPrice,
            Quantity = quantity,
            SupplierId = supplierId,
            EffectiveAt = now.AddTicks(_lines++ * TimeSpan.TicksPerMicrosecond),
            CreatedAt = now,
            CreatedBy = _request.UserId,
        });
    }

    /// <summary>TS-018.Q1: a page of entries, newest first, and the summary over all entries of the item.</summary>
    public async Task<PriceHistoryDto> GetAsync(Guid rawMaterialId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var stockItemId = await _db.StockItems.AsNoTracking()
            .Where(i => i.ItemType == StockItemType.RawMaterial && i.RefId == rawMaterialId && _db.RawMaterials.Any(r => r.Id == rawMaterialId))
            .Select(i => (Guid?)i.Id)
            .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();
        var entries = _db.PriceHistory.AsNoTracking().Where(p => p.StockItemId == stockItemId);
        var total = await entries.LongCountAsync(cancellationToken);
        var quantity = await entries.SumAsync(p => p.Quantity, cancellationToken);
        var weighted = await entries.SumAsync(p => p.UnitPrice * p.Quantity, cancellationToken);
        var newest = entries.OrderByDescending(p => p.EffectiveAt).ThenByDescending(p => p.Id);
        var latest = await newest.Select(p => (decimal?)p.UnitPrice).FirstOrDefaultAsync(cancellationToken);
        var rows = await newest.Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);

        var lotIds = rows.Where(p => p.InventoryLotId != null).Select(p => p.InventoryLotId!.Value).ToList();
        var lots = await _db.InventoryLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Number, cancellationToken);
        var supplierIds = rows.Where(p => p.SupplierId != null).Select(p => p.SupplierId!.Value).Distinct().ToList();
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var items = rows.Select(p => new PriceHistoryEntryDto(p.Id, p.EffectiveAt, p.Source, p.UnitPrice, p.Quantity)
        {
            LotNumber = p.InventoryLotId is { } lot ? lots.GetValueOrDefault(lot) : null,
            SupplierName = p.SupplierId is { } supplier ? suppliers.GetValueOrDefault(supplier) : null,
        }).ToList();
        var envelope = PageResult<PriceHistoryEntryDto>.From(items, request, total);
        return new PriceHistoryDto(envelope.Items, envelope.Page, envelope.PageSize, envelope.TotalCount, envelope.HasNextPage, quantity)
        {
            LatestPrice = latest,
            AveragePrice = PriceSummary.Average(weighted, quantity),
        };
    }
}
