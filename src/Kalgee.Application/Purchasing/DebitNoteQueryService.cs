using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Reads of debit notes (TS-028 step 1); the tenant filter limits every query to the caller's company.</summary>
public sealed class DebitNoteQueryService
{
    private readonly IAppDbContext _db;

    public DebitNoteQueryService(IAppDbContext db) => _db = db;

    /// <summary>Newest first. Indexes: <c>ix_debit_notes_company_supplier_date</c>, <c>ix_debit_notes_company_bill</c>.</summary>
    public async Task<PageResult<DebitNoteDto>> ListAsync(DebitNoteQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.DebitNotes.AsNoTracking();
        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(n => n.SupplierId == supplierId);
        }

        if (query.PurchaseBillId is { } billId)
        {
            rows = rows.Where(n => n.PurchaseBillId == billId);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var notes = await rows.OrderByDescending(n => n.NoteDate).ThenByDescending(n => n.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<DebitNoteDto>.From(await ToDtosAsync(notes, cancellationToken), page, total);
    }

    public async Task<DebitNoteDto> GetAsync(Guid debitNoteId, CancellationToken cancellationToken)
    {
        var note = await _db.DebitNotes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == debitNoteId, cancellationToken) ?? throw new NotFoundException();
        return (await ToDtosAsync([note], cancellationToken))[0];
    }

    /// <summary>The notes with their lines, items, holdings and the tax of the bill lines' stored rates.</summary>
    private async Task<List<DebitNoteDto>> ToDtosAsync(List<DebitNote> notes, CancellationToken cancellationToken)
    {
        var noteIds = notes.Select(n => n.Id).ToList();
        var lines = await _db.DebitNoteLines.AsNoTracking().Where(l => noteIds.Contains(l.DebitNoteId)).OrderBy(l => l.Id).ToListAsync(cancellationToken);
        var billLineIds = lines.Select(l => l.PurchaseBillLineId).Distinct().ToList();
        var billLines = await _db.PurchaseBillLines.AsNoTracking().Where(l => billLineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
        var itemIds = billLines.Values.Select(l => l.StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        var lotIds = billLines.Values.Where(l => l.InventoryLotId != null).Select(l => l.InventoryLotId!.Value).ToList();
        var batchIds = billLines.Values.Where(l => l.StockBatchId != null).Select(l => l.StockBatchId!.Value).ToList();
        var numbers = await _db.InventoryLots.AsNoTracking().Where(h => lotIds.Contains(h.Id)).Select(h => new { h.Id, h.Number })
            .ToDictionaryAsync(h => h.Id, h => h.Number, cancellationToken);
        foreach (var batch in await _db.StockBatches.AsNoTracking().Where(h => batchIds.Contains(h.Id)).Select(h => new { h.Id, h.Number })
            .ToListAsync(cancellationToken))
        {
            numbers[batch.Id] = batch.Number;
        }

        var billIds = notes.Select(n => n.PurchaseBillId).Distinct().ToList();
        var bills = await _db.PurchaseBills.AsNoTracking().Where(b => billIds.Contains(b.Id)).Select(b => new { b.Id, b.Number })
            .ToDictionaryAsync(b => b.Id, b => b.Number, cancellationToken);
        var supplierIds = notes.Select(n => n.SupplierId).Distinct().ToList();
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        return [.. notes.Select(n => new DebitNoteDto(
            n.Id, n.Number, n.PurchaseBillId, bills[n.PurchaseBillId], n.SupplierId, suppliers[n.SupplierId], n.NoteDate, n.Reason,
            n.TaxableTotal, n.CgstTotal, n.SgstTotal, n.IgstTotal, n.GrandTotal,
            [.. lines.Where(l => l.DebitNoteId == n.Id).Select(l =>
            {
                var billLine = billLines[l.PurchaseBillLineId];
                var holdingId = (billLine.InventoryLotId ?? billLine.StockBatchId)!.Value;
                return new DebitNoteLineDto(
                    billLine.Id, infos[billLine.StockItemId].Name, numbers[holdingId], l.Quantity, l.NetRate, l.Taxable,
                    new LineTaxDto(billLine.IgstRate, billLine.CgstRate, billLine.SgstRate, l.CgstAmount, l.SgstAmount, l.IgstAmount));
            })]))];
    }
}
