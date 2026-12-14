using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Products;
using Kalgee.Application.Stock;
using Kalgee.Domain.Files;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// The commands on goods receipts (REQ-079, TS-026, SEC-BE-023). The purchase order row is locked before the open quantities are
/// read and before the engine locks the items, so two receipts of the same open quantity cannot both pass.
/// </summary>
public sealed class GoodsReceiptService
{
    private const string SourceType = "goods-receipt";

    private readonly IAppDbContext _db;
    private readonly GoodsReceiptQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public GoodsReceiptService(
        IAppDbContext db,
        GoodsReceiptQueryService queries,
        DocumentNumberService numbers,
        StockPostingService stock,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency)
    {
        _db = db;
        _queries = queries;
        _numbers = numbers;
        _stock = stock;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<GoodsReceiptDto> CreateAsync(GoodsReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var receivedOn = request.ReceivedOn ?? today;
        if (receivedOn > today)
        {
            throw new ValidationFailedException("receivedOn", "The receipt date cannot be in the future.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await PurchaseOrderLock.AcquireAsync(_db, CompanyId, request.PurchaseOrderId, cancellationToken);
        var order = await _db.PurchaseOrders.FirstAsync(o => o.Id == request.PurchaseOrderId, cancellationToken);
        var orderLines = await _db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == order.Id).ToListAsync(cancellationToken);
        if (!PurchaseOrderRules.Allows(PurchaseOrderAction.Receive, order.Status, order.Approval, orderLines.Any(l => l.ReceivedQty > 0)))
        {
            throw new BusinessRuleException(PurchasingProblemCodes.PoNotReceivable, "Goods are received only against an approved, not yet closed purchase order.");
        }

        var byId = orderLines.ToDictionary(l => l.Id);
        if (request.Lines.Any(l => !byId.ContainsKey(l.PurchaseOrderLineId)))
        {
            throw new ValidationFailedException("lines", "A line does not belong to this purchase order.");
        }

        foreach (var group in request.Lines.GroupBy(l => l.PurchaseOrderLineId))
        {
            EnsureOpen(byId[group.Key], group.Sum(l => l.Quantity));
        }

        var photos = await NewPhotosAsync(request.PhotoFileIds ?? [], null, cancellationToken);
        var lines = await StockLinesAsync(order.SupplierId, request.Lines, byId, cancellationToken);
        var receipt = new GoodsReceipt
        {
            Number = await _numbers.NextAsync(DocumentNumberService.GoodsReceipt, CompanyId, receivedOn, _clock.UtcNow, cancellationToken),
            PurchaseOrderId = order.Id,
            SupplierId = order.SupplierId,
            ReceivedOn = receivedOn,
            ChallanNumber = request.ChallanNumber.TrimToNull(),
            Notes = request.Notes.TrimToNull(),
        };
        var posted = await _stock.PostAsync(
            new StockPostingRequest(MovementSource.Purchase, lines) { SourceType = SourceType, SourceId = receipt.Id }, cancellationToken);

        _db.GoodsReceipts.Add(receipt);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            // One movement per received line, in line order.
            var movement = posted.Movements[i];
            var poLine = byId[request.Lines[i].PurchaseOrderLineId];
            poLine.ReceivedQty += request.Lines[i].Quantity;
            _db.GoodsReceiptLines.Add(new GoodsReceiptLine
            {
                GoodsReceiptId = receipt.Id,
                PurchaseOrderLineId = poLine.Id,
                StockItemId = poLine.StockItemId,
                Quantity = request.Lines[i].Quantity,
                UnitCost = poLine.Rate,
                InventoryLotId = movement.InventoryLotId,
                StockBatchId = movement.StockBatchId,
            });
        }

        AddPhotos(receipt.Id, photos, 0);
        order.Status = ReceiptRules.StatusAfter(orderLines.Select(l => (l.Quantity, l.ReceivedQty)));
        // The order's version moves with every receipt, also when its status stays.
        _db.Entry(order).Property(o => o.Status).IsModified = true;
        await SaveAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(receipt, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Attaches more photos; one already on this receipt stays as it is, so a repeated request changes nothing.</summary>
    public async Task<GoodsReceiptDto> AddPhotosAsync(Guid goodsReceiptId, FileIdListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var receipt = await _db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == goodsReceiptId, cancellationToken)
            ?? throw new NotFoundException();
        // The document row first, so two requests cannot pass the limit of ten together.
        await PurchaseOrderLock.AcquireAsync(_db, CompanyId, receipt.PurchaseOrderId, cancellationToken);
        var current = await _db.GoodsReceiptPhotos.AsNoTracking().Where(p => p.GoodsReceiptId == receipt.Id).Select(p => p.FileId)
            .ToListAsync(cancellationToken);
        var added = await NewPhotosAsync([.. request.FileIds.Except(current)], receipt.Id, cancellationToken);
        if (current.Count + added.Count > GoodsReceipt.MaxPhotos)
        {
            throw new BusinessRuleException(PurchasingProblemCodes.TooManyPhotos, "A goods receipt has at most 10 photos.");
        }

        AddPhotos(receipt.Id, added, current.Count);
        await SaveAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(receipt, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    private static void EnsureOpen(PurchaseOrderLine line, decimal requested)
    {
        if (ReceiptRules.Fits(line.Quantity, line.ReceivedQty, requested))
        {
            return;
        }

        throw new BusinessRuleException(PurchasingProblemCodes.ReceiptExceedsOpenQuantity, "More than the open quantity of the purchase order line.")
        {
            Extensions = new Dictionary<string, object>
            {
                ["purchaseOrderLineId"] = line.Id,
                ["open"] = ReceiptRules.OpenQuantity(line.Quantity, line.ReceivedQty),
                ["requested"] = requested,
            },
        };
    }

    private static BusinessRuleException ImageInUse() => new(ProductProblemCodes.ImageInUse, "A photo is already used by another goods receipt.");

    /// <summary>Own delivery photos (else 404) that no other receipt uses (422 <c>image-in-use</c>).</summary>
    private async Task<List<Guid>> NewPhotosAsync(IReadOnlyList<Guid> fileIds, Guid? goodsReceiptId, CancellationToken cancellationToken)
    {
        var ids = fileIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return ids;
        }

        var own = await _db.Files.AsNoTracking()
            .CountAsync(f => ids.Contains(f.Id) && f.Purpose == StoredFile.PurposeDeliveryPhoto, cancellationToken);
        if (own != ids.Count)
        {
            throw new NotFoundException();
        }

        return await _db.GoodsReceiptPhotos.AnyAsync(p => ids.Contains(p.FileId) && p.GoodsReceiptId != goodsReceiptId, cancellationToken)
            ? throw ImageInUse()
            : ids;
    }

    private void AddPhotos(Guid goodsReceiptId, List<Guid> fileIds, int first)
    {
        for (var i = 0; i < fileIds.Count; i++)
        {
            _db.GoodsReceiptPhotos.Add(new GoodsReceiptPhoto { GoodsReceiptId = goodsReceiptId, FileId = fileIds[i], SortOrder = (short)(first + i) });
        }
    }

    /// <summary>One new lot or batch per line at the PO rate, a lot with the PO's supplier.</summary>
    private async Task<List<StockLine>> StockLinesAsync(
        Guid supplierId, IReadOnlyList<GoodsReceiptLineRequest> lines, Dictionary<Guid, PurchaseOrderLine> orderLines, CancellationToken cancellationToken)
    {
        var itemIds = lines.Select(l => orderLines[l.PurchaseOrderLineId].StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var byId = items.ToDictionary(i => i.Id);
        var result = new List<StockLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var poLine = orderLines[lines[i].PurchaseOrderLineId];
            var item = byId[poLine.StockItemId];
            var info = infos[item.Id];
            NewHoldings.EnsureQuantity(lines[i].Quantity, info, $"lines[{i}].quantity");
            var input = lines[i].Holding;
            var holding = await NewHoldings.ResolveAsync(
                _db,
                item,
                info,
                new HoldingInput
                {
                    Number = input?.Number.TrimToNull(),
                    Quantity = lines[i].Quantity,
                    UnitCost = poLine.Rate,
                    ManufacturedOn = input?.ManufacturedOn,
                    ExpiryDate = input?.ExpiryDate,
                    SellingPrice = input?.SellingPrice,
                    Mrp = input?.Mrp,
                },
                $"lines[{i}].holding",
                cancellationToken);
            // The supplier of the order, also when it was made inactive after the order.
            result.Add(new ReceiveLine(item.Id, item.HoldingKind == HoldingKind.Lot ? holding with { SupplierId = supplierId } : holding));
        }

        return result;
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Two receipts attached the same photo at once: ux_goods_receipt_photos_company_file decides.
            throw ImageInUse();
        }
    }
}
