using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// Supplier returns (REQ-040, REQ-079, TS-028 step 1, SEC-BE-023): the bill row is locked before the returned quantities are read
/// and before the items; stock leaves the bill line's own lot or batch only through <see cref="StockPostingService"/>; the tax is
/// reversed at the rates the bill line stored. Nothing is saved when any line is refused.
/// </summary>
public sealed class DebitNoteService
{
    private const string SourceType = "debit-note";

    private readonly IAppDbContext _db;
    private readonly DebitNoteQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public DebitNoteService(
        IAppDbContext db,
        DebitNoteQueryService queries,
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

    public async Task<DebitNoteDto> CreateAsync(DebitNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var noteDate = request.NoteDate ?? today;
        if (noteDate > today)
        {
            throw new ValidationFailedException("noteDate", "The note date cannot be in the future.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // The bill of another company is not found; then the row is held until this transaction ends.
        await PayableLocks.BillsAsync(_db, CompanyId, [request.PurchaseBillId], cancellationToken);
        var bill = await _db.PurchaseBills.AsNoTracking().FirstAsync(b => b.Id == request.PurchaseBillId, cancellationToken);
        var billLines = await _db.PurchaseBillLines.Where(l => l.PurchaseBillId == bill.Id).ToDictionaryAsync(l => l.Id, cancellationToken);
        if (request.Lines.Any(l => !billLines.ContainsKey(l.PurchaseBillLineId)))
        {
            throw new ValidationFailedException("lines", "A line does not belong to this bill.");
        }

        var itemIds = request.Lines.Select(l => billLines[l.PurchaseBillLineId].StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = billLines[request.Lines[i].PurchaseBillLineId];
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[line.StockItemId], $"lines[{i}].quantity");
            if (request.Lines[i].Quantity > line.Quantity - line.ReturnedQty)
            {
                throw new BusinessRuleException(PurchasingProblemCodes.ReturnExceedsBilled, "More than the billed quantity that is not returned yet.")
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["purchaseBillLineId"] = line.Id,
                        ["returnable"] = line.Quantity - line.ReturnedQty,
                        ["requested"] = request.Lines[i].Quantity,
                    },
                };
            }
        }

        var number = await _numbers.NextAsync(DocumentNumberService.DebitNote, CompanyId, noteDate, _clock.UtcNow, cancellationToken);
        // Taxable already reversed per bill line by earlier notes, so the last return takes the remainder and the series sums to the bill.
        var billLineIds = request.Lines.Select(l => l.PurchaseBillLineId).ToList();
        var reversed = await _db.DebitNoteLines.Where(d => billLineIds.Contains(d.PurchaseBillLineId))
            .GroupBy(d => d.PurchaseBillLineId).Select(g => new { Id = g.Key, Taxable = g.Sum(d => d.Taxable) })
            .ToDictionaryAsync(x => x.Id, x => x.Taxable, cancellationToken);
        var splits = request.Lines.Select(l =>
        {
            var line = billLines[l.PurchaseBillLineId];
            // Pro rata from the stored taxable (TS-028 step 1); the return that takes the last quantity takes the remainder.
            var taxable = l.Quantity == line.Quantity - line.ReturnedQty
                ? line.Taxable - reversed.GetValueOrDefault(line.Id)
                : Math.Round(line.Taxable * l.Quantity / line.Quantity, 2, MidpointRounding.AwayFromZero);
            return TaxCalculator.Calculate(taxable, line.IgstRate + line.CgstRate + line.SgstRate, inclusive: false, TaxType.Taxable, bill.SupplyType);
        }).ToList();
        var header = new DebitNote
        {
            Number = number,
            PurchaseBillId = bill.Id,
            SupplierId = bill.SupplierId,
            NoteDate = noteDate,
            Reason = request.Reason.Trim(),
            TaxableTotal = splits.Sum(s => s.TaxableValue),
            CgstTotal = splits.Sum(s => s.Cgst),
            SgstTotal = splits.Sum(s => s.Sgst),
            IgstTotal = splits.Sum(s => s.Igst),
            GrandTotal = splits.Sum(s => s.Total),
        };

        // Stock goes out of the lot or batch the bill line holds, or the whole return is refused (WB-2.1.4 AC 3).
        await _stock.PostAsync(
            new StockPostingRequest(
                MovementSource.Return,
                [.. request.Lines.Select(l =>
                {
                    var line = billLines[l.PurchaseBillLineId];
                    return new IssueLine(line.StockItemId, l.Quantity, (line.InventoryLotId ?? line.StockBatchId)!.Value);
                })])
            {
                SourceType = SourceType,
                SourceId = header.Id,
                Reason = header.Reason,
            },
            cancellationToken);

        _db.DebitNotes.Add(header);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = billLines[request.Lines[i].PurchaseBillLineId];
            line.ReturnedQty += request.Lines[i].Quantity;
            _db.DebitNoteLines.Add(new DebitNoteLine
            {
                DebitNoteId = header.Id,
                PurchaseBillLineId = line.Id,
                Quantity = request.Lines[i].Quantity,
                NetRate = line.NetRate,
                Taxable = splits[i].TaxableValue,
                CgstAmount = splits[i].Cgst,
                SgstAmount = splits[i].Sgst,
                IgstAmount = splits[i].Igst,
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        var dto = await _queries.GetAsync(header.Id, cancellationToken);
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }
}
