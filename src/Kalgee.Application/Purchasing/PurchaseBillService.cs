using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Products;
using Kalgee.Application.Stock;
using Kalgee.Domain.Files;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// The commands on purchase bills (REQ-039, TS-027, SEC-BE-023, SEC-BE-024). A bill on a goods receipt posts no stock: the order row
/// is locked before the billed quantities are read and before the items. A direct bill posts its lines as a purchase.
/// </summary>
public sealed class PurchaseBillService
{
    private const string SourceType = "purchase-bill";

    private const decimal MaxTotal = 9_999_999_999_999_999.99m;

    private const string AttachmentIndex = "ux_purchase_bills_company_attachment";

    private readonly IAppDbContext _db;
    private readonly PurchaseBillQueryService _queries;
    private readonly PurchaseOrderQueryService _orders;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly IPriceHistoryWriter _prices;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public PurchaseBillService(
        IAppDbContext db,
        PurchaseBillQueryService queries,
        PurchaseOrderQueryService orders,
        DocumentNumberService numbers,
        StockPostingService stock,
        IPriceHistoryWriter prices,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency)
    {
        _db = db;
        _queries = queries;
        _orders = orders;
        _numbers = numbers;
        _stock = stock;
        _prices = prices;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<PurchaseBillDto> CreateAsync(PurchaseBillRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BillDate > await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken))
        {
            throw new ValidationFailedException("billDate", "The bill date cannot be in the future.");
        }

        var supplier = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SupplierId, cancellationToken)
            ?? throw new NotFoundException();
        await PurchaseRates.EnsureKnownAsync(
            _db,
            [.. request.Lines.Select(l => l.IgstRate), request.FreightIgstRate ?? 0, request.OtherChargesIgstRate ?? 0],
            cancellationToken);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var receipt = request.GoodsReceiptId is { } receiptId ? await ReceiptAsync(receiptId, supplier, request, cancellationToken) : null;
        if (receipt is null && !supplier.Active)
        {
            throw new BusinessRuleException(PurchasingProblemCodes.SupplierInactive, "The supplier is inactive.");
        }

        if (request.AttachmentFileId is { } fileId)
        {
            await EnsureAttachmentAsync(fileId, null, cancellationToken);
        }

        // The number first: the counter row of the bill date's financial year is held until commit, so bills of one year pass one at a time
        // and the check below sees them; two bills of different years are left to the unique index.
        var number = await _numbers.NextAsync(DocumentNumberService.PurchaseBill, CompanyId, request.BillDate, _clock.UtcNow, cancellationToken);
        var billNumber = request.SupplierBillNumber.Trim();
#pragma warning disable CA1304, CA1311, CA1862 // Translated to lower() in the database, as the unique index is.
        var lower = billNumber.ToLower();
        if (await _db.PurchaseBills.AnyAsync(b => b.SupplierId == supplier.Id && b.SupplierBillNumber.ToLower() == lower, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw NumberTaken();
        }

        // The item of each line: the receipt line's on a receipt bill, the named one on a direct bill.
        var lineItemIds = request.Lines
            .Select(l => receipt is null ? l.StockItemId!.Value : receipt.Lines[l.GoodsReceiptLineId!.Value].StockItemId)
            .ToList();
        var itemIds = lineItemIds.Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        if (items.Count != itemIds.Count)
        {
            throw new NotFoundException();
        }

        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var itemsById = items.ToDictionary(i => i.Id);
        var lineItems = lineItemIds.Select(id => itemsById[id]).ToList();
        for (var i = 0; i < request.Lines.Count; i++)
        {
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[lineItems[i].Id], $"lines[{i}].quantity");
        }

        var supply = await _orders.SupplyWithAsync(supplier.StateCode, cancellationToken);
        var sums = BillTotals.Calculate(
            [.. request.Lines.Select(l => new DocumentLineInput(l.Quantity, l.Rate, l.IgstRate, l.Discount ?? 0))],
            (request.Freight ?? 0, request.FreightIgstRate ?? 0),
            (request.OtherCharges ?? 0, request.OtherChargesIgstRate ?? 0),
            request.RoundOff ?? 0,
            supply);
        if (sums.GrandTotal is < 0 or > MaxTotal)
        {
            throw new ValidationFailedException("lines", "The bill total is out of range.");
        }

        var bill = new PurchaseBill
        {
            Number = number,
            SupplierId = supplier.Id,
            SupplierBillNumber = billNumber,
            BillDate = request.BillDate,
            DueDate = request.BillDate.AddDays(supplier.PaymentTermsDays),
            GoodsReceiptId = request.GoodsReceiptId,
            SupplierGstin = supplier.Gstin,
            SupplierStateCode = supplier.StateCode,
            SupplyType = supply,
            Freight = request.Freight ?? 0,
            FreightIgstRate = request.FreightIgstRate ?? 0,
            FreightCgstAmount = sums.Freight.Amounts.Cgst,
            FreightSgstAmount = sums.Freight.Amounts.Sgst,
            FreightIgstAmount = sums.Freight.Amounts.Igst,
            OtherCharges = request.OtherCharges ?? 0,
            OtherChargesIgstRate = request.OtherChargesIgstRate ?? 0,
            OtherChargesCgstAmount = sums.OtherCharges.Amounts.Cgst,
            OtherChargesSgstAmount = sums.OtherCharges.Amounts.Sgst,
            OtherChargesIgstAmount = sums.OtherCharges.Amounts.Igst,
            RoundOff = request.RoundOff ?? 0,
            Subtotal = sums.Subtotal,
            CgstTotal = sums.Cgst,
            SgstTotal = sums.Sgst,
            IgstTotal = sums.Igst,
            GrandTotal = sums.GrandTotal,
            AttachmentFileId = request.AttachmentFileId,
        };
        var netRates = request.Lines.Select((l, i) => BillCostRule.NetRate(sums.Lines[i].Amounts.TaxableValue, l.Quantity)).ToList();
        var hsnCodes = await HsnCodesAsync(items, cancellationToken);
        var holdings = receipt is null
            ? await PostDirectAsync(bill, request.Lines, lineItems, infos, netRates, cancellationToken)
            : await BillReceiptAsync(bill, request.Lines, receipt, netRates, cancellationToken);

        _db.PurchaseBills.Add(bill);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = sums.Lines[i];
            _db.PurchaseBillLines.Add(new PurchaseBillLine
            {
                PurchaseBillId = bill.Id,
                LineNo = (short)(i + 1),
                StockItemId = lineItems[i].Id,
                HsnCode = lineItems[i].ItemType == StockItemType.FinishedGood ? hsnCodes[lineItems[i].RefId] : null,
                GoodsReceiptLineId = request.Lines[i].GoodsReceiptLineId,
                InventoryLotId = holdings[i].LotId,
                StockBatchId = holdings[i].BatchId,
                Quantity = request.Lines[i].Quantity,
                Rate = request.Lines[i].Rate,
                Discount = request.Lines[i].Discount ?? 0,
                NetRate = netRates[i],
                Taxable = line.Amounts.TaxableValue,
                IgstRate = line.IgstRate,
                CgstRate = line.CgstRate,
                SgstRate = line.SgstRate,
                CgstAmount = line.Amounts.Cgst,
                SgstAmount = line.Amounts.Sgst,
                IgstAmount = line.Amounts.Igst,
            });
        }

        await SaveAsync(cancellationToken);
        var dto = await _queries.ToDtoAsync(bill, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Sets or replaces the attached file; the bill itself is never edited (OQ-63).</summary>
    public async Task<PurchaseBillDto> SetAttachmentAsync(Guid purchaseBillId, BillAttachmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var bill = await _db.PurchaseBills.FirstOrDefaultAsync(b => b.Id == purchaseBillId, cancellationToken) ?? throw new NotFoundException();
        await EnsureAttachmentAsync(request.FileId, bill.Id, cancellationToken);
        RowVersion.Ensure(bill, request.Version);
        bill.AttachmentFileId = request.FileId;
        await SaveAsync(cancellationToken);
        return await _queries.ToDtoAsync(bill, cancellationToken);
    }

    private static ConflictException NumberTaken() =>
        new(PurchasingProblemCodes.BillNumberTaken, "A bill with this number of the supplier is already entered.");

    private static ConflictException AttachmentInUse() => new(ProductProblemCodes.ImageInUse, "The file is already attached to another bill.");

    /// <summary>An own file of purpose <c>purchase-bill</c> (else 404) that no other bill holds (409 <c>image-in-use</c>).</summary>
    private async Task EnsureAttachmentAsync(Guid fileId, Guid? purchaseBillId, CancellationToken cancellationToken)
    {
        if (!await _db.Files.AnyAsync(f => f.Id == fileId && f.Purpose == StoredFile.PurposePurchaseBill, cancellationToken))
        {
            throw new NotFoundException();
        }

        if (await _db.PurchaseBills.AnyAsync(b => b.AttachmentFileId == fileId && b.Id != purchaseBillId, cancellationToken))
        {
            throw AttachmentInUse();
        }
    }

    /// <summary>The receipt of the supplier with its order locked, then its lines and theirs, and the billed quantities within the received.</summary>
    private async Task<BilledReceipt> ReceiptAsync(Guid goodsReceiptId, Supplier supplier, PurchaseBillRequest request, CancellationToken cancellationToken)
    {
        var receipt = await _db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == goodsReceiptId, cancellationToken)
            ?? throw new NotFoundException();
        if (receipt.SupplierId != supplier.Id)
        {
            throw new BusinessRuleException(PurchasingProblemCodes.GrnSupplierMismatch, "The goods receipt is of another supplier.");
        }

        await PurchaseOrderLock.AcquireAsync(_db, CompanyId, receipt.PurchaseOrderId, cancellationToken);
        var lines = await _db.GoodsReceiptLines.Where(l => l.GoodsReceiptId == receipt.Id).ToDictionaryAsync(l => l.Id, cancellationToken);
        if (request.Lines.Any(l => !lines.ContainsKey(l.GoodsReceiptLineId!.Value)))
        {
            throw new ValidationFailedException("lines", "A line does not belong to this goods receipt.");
        }

        foreach (var group in request.Lines.GroupBy(l => l.GoodsReceiptLineId!.Value))
        {
            var line = lines[group.Key];
            var requested = group.Sum(l => l.Quantity);
            if (requested > line.Quantity - line.BilledQty)
            {
                throw new BusinessRuleException(PurchasingProblemCodes.BillExceedsReceived, "More than the received quantity that is not billed yet.")
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["goodsReceiptLineId"] = line.Id,
                        ["unbilled"] = line.Quantity - line.BilledQty,
                        ["requested"] = requested,
                    },
                };
            }
        }

        var orderLines = await _db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == receipt.PurchaseOrderId)
            .ToDictionaryAsync(l => l.Id, cancellationToken);
        return new BilledReceipt(lines, orderLines);
    }

    /// <summary>One new lot or batch per line at the net rate, and its price (decision 1).</summary>
    private async Task<List<(Guid? LotId, Guid? BatchId)>> PostDirectAsync(
        PurchaseBill bill,
        IReadOnlyList<PurchaseBillLineRequest> lines,
        List<StockItem> lineItems,
        Dictionary<Guid, StockItemInfo> infos,
        List<decimal> netRates,
        CancellationToken cancellationToken)
    {
        var stockLines = new List<StockLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var item = lineItems[i];
            var input = lines[i].Holding;
            var holding = await NewHoldings.ResolveAsync(
                _db,
                item,
                infos[item.Id],
                new HoldingInput
                {
                    Number = input?.Number.TrimToNull(),
                    Quantity = lines[i].Quantity,
                    UnitCost = netRates[i],
                    ManufacturedOn = input?.ManufacturedOn,
                    ExpiryDate = input?.ExpiryDate,
                    SellingPrice = input?.SellingPrice,
                    Mrp = input?.Mrp,
                },
                $"lines[{i}].holding",
                cancellationToken);
            stockLines.Add(new ReceiveLine(item.Id, item.HoldingKind == HoldingKind.Lot ? holding with { SupplierId = bill.SupplierId } : holding));
        }

        var posted = await _stock.PostAsync(
            new StockPostingRequest(MovementSource.Purchase, stockLines) { SourceType = SourceType, SourceId = bill.Id }, cancellationToken);
        var holdings = new List<(Guid? LotId, Guid? BatchId)>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            // One movement per line, in line order.
            var movement = posted.Movements[i];
            holdings.Add((movement.InventoryLotId, movement.StockBatchId));
            _prices.AddPurchase(movement.StockItemId, movement.InventoryLotId, netRates[i], lines[i].Quantity, bill.SupplierId);
        }

        return holdings;
    }

    /// <summary>
    /// No stock moves (decision 1): the billed quantities grow, each received lot or batch takes the cost of its bill rates
    /// (decision 4) and the price history gets the net bill rate.
    /// </summary>
    private async Task<List<(Guid? LotId, Guid? BatchId)>> BillReceiptAsync(
        PurchaseBill bill, IReadOnlyList<PurchaseBillLineRequest> lines, BilledReceipt receipt, List<decimal> netRates, CancellationToken cancellationToken)
    {
        var receiptLineIds = lines.Select(l => l.GoodsReceiptLineId!.Value).Distinct().ToList();
        var earlier = await _db.PurchaseBillLines.AsNoTracking()
            .Where(l => l.GoodsReceiptLineId != null && receiptLineIds.Contains(l.GoodsReceiptLineId.Value))
            .Select(l => new { Id = l.GoodsReceiptLineId!.Value, l.Quantity, l.NetRate })
            .ToListAsync(cancellationToken);
        // Every item before the first one is changed, in id order.
        await _stock.LockAsync([.. receiptLineIds.Select(id => receipt.Lines[id].StockItemId)], cancellationToken);
        foreach (var id in receiptLineIds)
        {
            var line = receipt.Lines[id];
            var billed = earlier.Where(e => e.Id == id).Select(e => (e.Quantity, e.NetRate))
                .Concat(lines.Select((l, i) => (l, i)).Where(x => x.l.GoodsReceiptLineId == id).Select(x => (x.l.Quantity, netRates[x.i])));
            await _stock.SetHoldingCostAsync(
                line.StockItemId, (line.InventoryLotId ?? line.StockBatchId)!.Value, BillCostRule.LotCost(line.Quantity, line.UnitCost, billed), cancellationToken);
        }

        var holdings = new List<(Guid? LotId, Guid? BatchId)>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = receipt.Lines[lines[i].GoodsReceiptLineId!.Value];
            line.BilledQty += lines[i].Quantity;
            receipt.OrderLines[line.PurchaseOrderLineId].BilledQty += lines[i].Quantity;
            holdings.Add((line.InventoryLotId, line.StockBatchId));
            _prices.AddPurchase(line.StockItemId, line.InventoryLotId, netRates[i], lines[i].Quantity, bill.SupplierId);
        }

        return holdings;
    }

    /// <summary>The HSN codes of the finished goods on the bill as they are now, by product; the bill keeps them.</summary>
    private async Task<Dictionary<Guid, string>> HsnCodesAsync(List<StockItem> items, CancellationToken cancellationToken)
    {
        var productIds = items.Where(i => i.ItemType == StockItemType.FinishedGood).Select(i => i.RefId).ToList();
        return await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.HsnCode, cancellationToken);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Two requests at once: the unique index decides. Its name is in the database's message.
            throw ex.InnerException!.Message.Contains(AttachmentIndex, StringComparison.Ordinal) ? AttachmentInUse() : NumberTaken();
        }
    }

    /// <summary>The lines of the billed receipt and of its order, tracked and read under the order's lock.</summary>
    private sealed record BilledReceipt(Dictionary<Guid, GoodsReceiptLine> Lines, Dictionary<Guid, PurchaseOrderLine> OrderLines);
}
