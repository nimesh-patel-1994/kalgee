using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Files;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Reads of goods receipts (TS-026 step 6); the tenant filter limits every query to the caller's company.</summary>
public sealed class GoodsReceiptQueryService
{
    private readonly IAppDbContext _db;

    public GoodsReceiptQueryService(IAppDbContext db) => _db = db;

    /// <summary>TS-026.Q1, newest first. Indexes: <c>ix_goods_receipts_company_po</c>, <c>ux_goods_receipts_company_number</c> (the company alone).</summary>
    public async Task<PageResult<GoodsReceiptSummaryDto>> ListAsync(GoodsReceiptQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.GoodsReceipts.AsNoTracking();
        if (query.PurchaseOrderId is { } orderId)
        {
            rows = rows.Where(r => r.PurchaseOrderId == orderId);
        }

        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(r => r.SupplierId == supplierId);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var receipts = await rows.OrderByDescending(r => r.ReceivedOn).ThenByDescending(r => r.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        var ids = receipts.Select(r => r.Id).ToList();
        var orderIds = receipts.Select(r => r.PurchaseOrderId).Distinct().ToList();
        var supplierIds = receipts.Select(r => r.SupplierId).Distinct().ToList();
        var orders = await _db.PurchaseOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number, cancellationToken);
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var unbilled = await _db.GoodsReceiptLines.AsNoTracking().Where(l => ids.Contains(l.GoodsReceiptId) && l.BilledQty < l.Quantity)
            .Select(l => l.GoodsReceiptId).Distinct().ToListAsync(cancellationToken);
        return PageResult<GoodsReceiptSummaryDto>.From(
            [.. receipts.Select(r => new GoodsReceiptSummaryDto(r.Id, r.Number, r.PurchaseOrderId, orders[r.PurchaseOrderId], suppliers[r.SupplierId], r.ReceivedOn)
            {
                FullyBilled = !unbilled.Contains(r.Id),
            })],
            page,
            total);
    }

    public async Task<GoodsReceiptDto> GetAsync(Guid goodsReceiptId, CancellationToken cancellationToken)
    {
        var receipt = await _db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == goodsReceiptId, cancellationToken)
            ?? throw new NotFoundException();
        return await ToDtoAsync(receipt, cancellationToken);
    }

    /// <summary>The receipt with its lines in the order of the PO lines, their holdings as they are now, and its photos.</summary>
    internal async Task<GoodsReceiptDto> ToDtoAsync(GoodsReceipt receipt, CancellationToken cancellationToken)
    {
        var rows = await (
            from l in _db.GoodsReceiptLines.AsNoTracking()
            join p in _db.PurchaseOrderLines on l.PurchaseOrderLineId equals p.Id
            where l.GoodsReceiptId == receipt.Id
            orderby p.LineNo, l.Id
            select l).ToListAsync(cancellationToken);
        var itemIds = rows.Select(l => l.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var lotIds = rows.Where(l => l.InventoryLotId != null).Select(l => l.InventoryLotId!.Value).ToList();
        var batchIds = rows.Where(l => l.StockBatchId != null).Select(l => l.StockBatchId!.Value).ToList();
        var holdings = new List<StockHolding>(await _db.InventoryLots.AsNoTracking().Where(h => lotIds.Contains(h.Id)).ToListAsync(cancellationToken));
        holdings.AddRange(await _db.StockBatches.AsNoTracking().Where(h => batchIds.Contains(h.Id)).ToListAsync(cancellationToken));
        var byHolding = holdings.ToDictionary(h => h.Id);
        var files = await (
            from p in _db.GoodsReceiptPhotos.AsNoTracking()
            join f in _db.Files.AsNoTracking() on p.FileId equals f.Id
            where p.GoodsReceiptId == receipt.Id
            orderby p.SortOrder, p.FileId
            select f).ToListAsync(cancellationToken);
        var orderNumber = await _db.PurchaseOrders.AsNoTracking().Where(o => o.Id == receipt.PurchaseOrderId).Select(o => o.Number).FirstAsync(cancellationToken);
        var supplier = await _db.Suppliers.AsNoTracking().Where(s => s.Id == receipt.SupplierId).Select(s => s.Name).FirstAsync(cancellationToken);
        var receivedBy = await _db.Users.AsNoTracking().Where(u => u.Id == receipt.CreatedBy).Select(u => u.FullName).FirstOrDefaultAsync(cancellationToken);

        return new GoodsReceiptDto(
            receipt.Id, receipt.Number, receipt.PurchaseOrderId, orderNumber, supplier, receipt.ReceivedOn,
            [.. rows.Select(l =>
            {
                var holding = byHolding[(l.InventoryLotId ?? l.StockBatchId)!.Value];
                var info = infos[l.StockItemId];
                return new GoodsReceiptLineDto(
                    l.Id, l.PurchaseOrderLineId, l.StockItemId, info.Name, info.UnitCode, l.Quantity, l.UnitCost, holding.Id, holding.Number, l.BilledQty)
                {
                    HoldingKind = holding.Kind,
                    ExpiryDate = holding.ExpiryDate,
                };
            })],
            [.. files.Select(f => new FileRefDto(f.Id, f.Purpose, f.ContentType, f.SizeBytes) { OriginalName = f.OriginalName })])
        {
            ChallanNumber = receipt.ChallanNumber,
            Notes = receipt.Notes,
            ReceivedByName = receivedBy,
            FullyBilled = rows.All(l => l.BilledQty >= l.Quantity),
        };
    }
}
