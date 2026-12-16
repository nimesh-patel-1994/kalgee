using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Files;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Reads of purchase bills (TS-027 step 5); the tenant filter limits every query to the caller's company.</summary>
public sealed class PurchaseBillQueryService
{
    private readonly IAppDbContext _db;
    private readonly PurchaseOrderQueryService _orders;

    public PurchaseBillQueryService(IAppDbContext db, PurchaseOrderQueryService orders)
    {
        _db = db;
        _orders = orders;
    }

    /// <summary>TS-027.Q1, newest first. Indexes: <c>ix_purchase_bills_company_supplier_date</c>, <c>ix_purchase_bills_company_date</c>.</summary>
    public async Task<PageResult<PurchaseBillSummaryDto>> ListAsync(PurchaseBillQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.PurchaseBills.AsNoTracking();
        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(b => b.SupplierId == supplierId);
        }

        if (query.FromDate is { } from)
        {
            rows = rows.Where(b => b.BillDate >= from);
        }

        if (query.ToDate is { } to)
        {
            rows = rows.Where(b => b.BillDate <= to);
        }

        // Open is what SupplierBalance.BillOutstanding says is above 0: the total less allocations and debit notes.
        rows = (query.Status?.TrimToNull() ?? "all") switch
        {
            "all" => rows,
            "open" => rows.Where(b => b.GrandTotal
                - (_db.PaymentAllocations.Where(a => a.PurchaseBillId == b.Id).Sum(a => (decimal?)a.Amount) ?? 0m)
                - (_db.DebitNotes.Where(n => n.PurchaseBillId == b.Id).Sum(n => (decimal?)n.GrandTotal) ?? 0m) > 0m),
            "paid" => rows.Where(b => b.GrandTotal
                - (_db.PaymentAllocations.Where(a => a.PurchaseBillId == b.Id).Sum(a => (decimal?)a.Amount) ?? 0m)
                - (_db.DebitNotes.Where(n => n.PurchaseBillId == b.Id).Sum(n => (decimal?)n.GrandTotal) ?? 0m) <= 0m),
            _ => throw new ValidationFailedException("status", "status must be one of: open, paid, all."),
        };

        if (query.Q?.TrimToNull() is { } q)
        {
            var upper = q.ToUpperInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Translated to lower() in the database.
            var lower = q.ToLower();
            rows = rows.Where(b => b.Number.Contains(upper) || b.SupplierBillNumber.ToLower().Contains(lower));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var bills = await rows.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        var settled = await PayableBalances.ForBillsAsync(_db, [.. bills.Select(b => b.Id)], cancellationToken);
        var supplierIds = bills.Select(b => b.SupplierId).Distinct().ToList();
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return PageResult<PurchaseBillSummaryDto>.From(
            [.. bills.Select(b => new PurchaseBillSummaryDto(
                b.Id, b.Number, b.SupplierId, suppliers[b.SupplierId], b.SupplierBillNumber, b.BillDate, b.DueDate, b.GrandTotal,
                settled.OutstandingOf(b.Id, b.GrandTotal))
            {
                GoodsReceiptId = b.GoodsReceiptId,
            })],
            page,
            total);
    }

    public async Task<PurchaseBillDto> GetAsync(Guid purchaseBillId, CancellationToken cancellationToken)
    {
        var bill = await _db.PurchaseBills.AsNoTracking().FirstOrDefaultAsync(b => b.Id == purchaseBillId, cancellationToken)
            ?? throw new NotFoundException();
        return await ToDtoAsync(bill, cancellationToken);
    }

    /// <summary>The unbilled lines of a receipt at the order's rate, with the product's GST rate or else the order line's (TS-027 step 5).</summary>
    public async Task<PurchaseBillDraftDto> DraftAsync(Guid goodsReceiptId, CancellationToken cancellationToken)
    {
        var receipt = await _db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == goodsReceiptId, cancellationToken)
            ?? throw new NotFoundException();
        var rows = await (
            from l in _db.GoodsReceiptLines.AsNoTracking()
            join p in _db.PurchaseOrderLines.AsNoTracking() on l.PurchaseOrderLineId equals p.Id
            where l.GoodsReceiptId == receipt.Id && l.BilledQty < l.Quantity
            orderby p.LineNo, l.Id
            select new { Line = l, Order = p }).ToListAsync(cancellationToken);
        var itemIds = rows.Select(r => r.Line.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var productIds = items.Where(i => i.ItemType == StockItemType.FinishedGood).Select(i => i.RefId).ToList();
        var rates = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.TaxType == TaxType.Taxable ? p.IgstRate : 0m, cancellationToken);
        var byId = items.ToDictionary(i => i.Id);
        var state = await _db.Suppliers.AsNoTracking().Where(s => s.Id == receipt.SupplierId).Select(s => s.StateCode).FirstAsync(cancellationToken);

        return new PurchaseBillDraftDto(
            receipt.Id,
            receipt.SupplierId,
            await _orders.SupplyWithAsync(state, cancellationToken),
            [.. rows.Select(r =>
            {
                var item = byId[r.Line.StockItemId];
                var info = infos[item.Id];
                var rate = item.ItemType == StockItemType.FinishedGood && rates.TryGetValue(item.RefId, out var product)
                    ? product
                    : r.Order.IgstRate + r.Order.CgstRate + r.Order.SgstRate;
                return new PurchaseBillDraftLineDto(r.Line.Id, info.Name, info.UnitCode, r.Line.Quantity - r.Line.BilledQty, r.Line.UnitCost, rate);
            })]);
    }

    /// <summary>The bill with its stored rates and amounts, the holdings and the attached file.</summary>
    internal async Task<PurchaseBillDto> ToDtoAsync(PurchaseBill bill, CancellationToken cancellationToken)
    {
        var lines = await _db.PurchaseBillLines.AsNoTracking().Where(l => l.PurchaseBillId == bill.Id).OrderBy(l => l.LineNo)
            .ToListAsync(cancellationToken);
        var itemIds = lines.Select(l => l.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var byId = items.ToDictionary(i => i.Id);
        var lotIds = lines.Where(l => l.InventoryLotId != null).Select(l => l.InventoryLotId!.Value).ToList();
        var batchIds = lines.Where(l => l.StockBatchId != null).Select(l => l.StockBatchId!.Value).ToList();
        var numbers = await _db.InventoryLots.AsNoTracking().Where(h => lotIds.Contains(h.Id)).Select(h => new { h.Id, h.Number })
            .ToDictionaryAsync(h => h.Id, h => h.Number, cancellationToken);
        foreach (var batch in await _db.StockBatches.AsNoTracking().Where(h => batchIds.Contains(h.Id)).Select(h => new { h.Id, h.Number })
            .ToListAsync(cancellationToken))
        {
            numbers[batch.Id] = batch.Number;
        }

        var supplier = await _db.Suppliers.AsNoTracking().Where(s => s.Id == bill.SupplierId).Select(s => s.Name).FirstAsync(cancellationToken);
        var receiptNumber = bill.GoodsReceiptId is { } receiptId
            ? await _db.GoodsReceipts.AsNoTracking().Where(r => r.Id == receiptId).Select(r => r.Number).FirstAsync(cancellationToken)
            : null;
        var file = bill.AttachmentFileId is { } fileId
            ? await _db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken)
            : null;
        var inter = bill.SupplyType == SupplyType.InterState;

        var done = (await PayableBalances.ForBillsAsync(_db, [bill.Id], cancellationToken)).GetValueOrDefault(bill.Id, PayableBalances.Settled.None);
        return new PurchaseBillDto(
            bill.Id, bill.Number, bill.SupplierId, supplier, bill.SupplierBillNumber, bill.BillDate, bill.DueDate, bill.GrandTotal,
            SupplierBalance.BillOutstanding(bill.GrandTotal, done.Allocated, done.DebitNotes), bill.SupplyType, bill.Subtotal, bill.Freight, bill.OtherCharges, bill.CgstTotal, bill.SgstTotal, bill.IgstTotal,
            bill.RoundOff,
            [.. lines.Select(l =>
            {
                var item = byId[l.StockItemId];
                var info = infos[item.Id];
                var holdingId = l.InventoryLotId ?? l.StockBatchId;
                return new PurchaseBillLineDto(
                    l.Id, l.StockItemId, info.Name, info.UnitCode, l.Quantity, l.Rate, l.Discount, l.NetRate, l.Taxable,
                    new LineTaxDto(l.IgstRate, l.CgstRate, l.SgstRate, l.CgstAmount, l.SgstAmount, l.IgstAmount), l.ReturnedQty)
                {
                    HsnCode = l.HsnCode,
                    GoodsReceiptLineId = l.GoodsReceiptLineId,
                    HoldingId = holdingId,
                    HoldingNumber = holdingId is { } h ? numbers.GetValueOrDefault(h) : null,
                };
            })],
            PaidAmount: done.Allocated,
            DebitNoteTotal: done.DebitNotes,
            Version: bill.Version)
        {
            GoodsReceiptId = bill.GoodsReceiptId,
            SupplierGstin = bill.SupplierGstin,
            SupplierStateCode = bill.SupplierStateCode,
            GoodsReceiptNumber = receiptNumber,
            FreightTax = ChargeTax(inter, bill.FreightIgstRate, bill.FreightCgstAmount, bill.FreightSgstAmount, bill.FreightIgstAmount),
            OtherChargesTax = ChargeTax(
                inter, bill.OtherChargesIgstRate, bill.OtherChargesCgstAmount, bill.OtherChargesSgstAmount, bill.OtherChargesIgstAmount),
            Attachment = file is null ? null : new FileRefDto(file.Id, file.Purpose, file.ContentType, file.SizeBytes) { OriginalName = file.OriginalName },
        };
    }

    /// <summary>The chosen rate as applied to the supply, as on the lines.</summary>
    private static LineTaxDto ChargeTax(bool inter, decimal rate, decimal cgst, decimal sgst, decimal igst) =>
        new(inter ? rate : 0, inter ? 0 : rate / 2, inter ? 0 : rate / 2, cgst, sgst, igst);
}
