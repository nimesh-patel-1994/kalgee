using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// Customer returns (REQ-045, TS-033 step 1, SEC-BE-026): the invoice row is locked before the returned quantities are read and
/// before the items; stock goes back to the batch the invoice line took it from, only through <see cref="StockPostingService"/>; the
/// tax is reversed at the rates the invoice line stored; the number is taken last. Nothing is saved when any line is refused.
/// </summary>
public sealed class CreditNoteService
{
    private const string SourceType = "credit-note";

    private readonly IAppDbContext _db;
    private readonly CreditNoteQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly StockPostingService _stock;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public CreditNoteService(
        IAppDbContext db,
        CreditNoteQueryService queries,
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

    public async Task<CreditNoteDto> CreateAsync(CreditNoteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var noteDate = request.NoteDate ?? today;
        if (noteDate > today)
        {
            throw new ValidationFailedException("noteDate", "The note date cannot be in the future.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // The invoice of another company is not found; then the row is held until this transaction ends.
        await ReceivableLocks.InvoicesAsync(_db, CompanyId, [request.SalesInvoiceId], cancellationToken);
        var invoice = await _db.SalesInvoices.AsNoTracking().FirstAsync(i => i.Id == request.SalesInvoiceId, cancellationToken);
        if (invoice.Status == SalesInvoiceStatus.Cancelled)
        {
            throw new BusinessRuleException(SalesProblemCodes.InvoiceCancelled, "A cancelled invoice cannot take a return.");
        }

        if (noteDate < invoice.InvoiceDate)
        {
            throw new ValidationFailedException("noteDate", "The note date cannot be before the invoice date.");
        }

        // Read after the lock, tracked: the returned quantities are the committed ones and are written back below.
        var invoiceLines = await _db.SalesInvoiceLines.Where(l => l.SalesInvoiceId == invoice.Id).ToDictionaryAsync(l => l.Id, cancellationToken);
        if (request.Lines.Any(l => !invoiceLines.ContainsKey(l.SalesInvoiceLineId)))
        {
            throw new ValidationFailedException("lines", "A line does not belong to this invoice.");
        }

        var itemIds = request.Lines.Select(l => invoiceLines[l.SalesInvoiceLineId].StockItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToListAsync(cancellationToken);
        var infos = await StockItemNames.ReadAsync(_db, items, cancellationToken);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = invoiceLines[request.Lines[i].SalesInvoiceLineId];
            NewHoldings.EnsureQuantity(request.Lines[i].Quantity, infos[line.StockItemId], $"lines[{i}].quantity");
            var returnable = CreditNoteReversal.Returnable(line.Quantity, line.ReturnedQty);
            if (request.Lines[i].Quantity > returnable)
            {
                throw new BusinessRuleException(SalesProblemCodes.ReturnExceedsSold, "More than the sold quantity that is not returned yet.")
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["lineIndex"] = i,
                        ["salesInvoiceLineId"] = line.Id,
                        ["returnable"] = returnable,
                        ["requested"] = request.Lines[i].Quantity,
                    },
                };
            }
        }

        // Taxable already reversed per invoice line by earlier notes, so the last return takes the remainder and the series sums to the line.
        var invoiceLineIds = request.Lines.Select(l => l.SalesInvoiceLineId).ToList();
        var reversed = await _db.CreditNoteLines.Where(n => invoiceLineIds.Contains(n.SalesInvoiceLineId))
            .GroupBy(n => n.SalesInvoiceLineId)
            .Select(g => new Reversed(g.Key, g.Sum(n => n.Taxable), g.Sum(n => n.CgstAmount), g.Sum(n => n.SgstAmount), g.Sum(n => n.IgstAmount)))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var splits = request.Lines.Select(l =>
        {
            var line = invoiceLines[l.SalesInvoiceLineId];
            var before = reversed.GetValueOrDefault(line.Id) ?? new Reversed(line.Id, 0, 0, 0, 0);
            var taxable = CreditNoteReversal.Taxable(line.Taxable, line.Quantity, line.ReturnedQty, before.Taxable, l.Quantity);
            var split = TaxCalculator.Calculate(taxable, line.IgstRate + line.CgstRate + line.SgstRate, inclusive: false, line.TaxType, invoice.SupplyType);
            var last = l.Quantity == CreditNoteReversal.Returnable(line.Quantity, line.ReturnedQty);
            return split with
            {
                Cgst = CreditNoteReversal.Tax(split.Cgst, line.CgstAmount, before.Cgst, last),
                Sgst = CreditNoteReversal.Tax(split.Sgst, line.SgstAmount, before.Sgst, last),
                Igst = CreditNoteReversal.Tax(split.Igst, line.IgstAmount, before.Igst, last),
            };
        }).ToList();

        // Goods that are not damaged go back to the batch they were sold from, whether or not it has expired since (REQ-045 AC 1).
        var noteId = Guid.CreateVersion7();
        var restocked = request.Lines.Where(l => l.Restock).ToList();
        if (restocked.Count > 0)
        {
            await _stock.PostAsync(
                new StockPostingRequest(
                    MovementSource.Return,
                    [.. restocked.Select(l =>
                    {
                        var line = invoiceLines[l.SalesInvoiceLineId];
                        return (StockLine)new IncreaseLine(line.StockItemId, line.StockBatchId, l.Quantity);
                    })])
                {
                    SourceType = SourceType,
                    SourceId = noteId,
                    Reason = request.Reason.Trim(),
                },
                cancellationToken);
        }

        // The number last (lock order).
        var number = await _numbers.NextAsync(CreditNote.SeriesCode, CompanyId, noteDate, _clock.UtcNow, cancellationToken);
        var beforeRounding = splits.Sum(s => s.TaxableValue + s.Tax);
        var grandTotal = Math.Round(beforeRounding, 0, MidpointRounding.AwayFromZero);
        var header = new CreditNote(noteId)
        {
            Number = number,
            SalesInvoiceId = invoice.Id,
            CustomerId = invoice.CustomerId,
            NoteDate = noteDate,
            Reason = request.Reason.Trim(),
            InvoiceType = invoice.InvoiceType,
            SupplyType = invoice.SupplyType,
            PlaceOfSupplyStateCode = invoice.PlaceOfSupplyStateCode,
            TaxableTotal = splits.Sum(s => s.TaxableValue),
            CgstTotal = splits.Sum(s => s.Cgst),
            SgstTotal = splits.Sum(s => s.Sgst),
            IgstTotal = splits.Sum(s => s.Igst),
            RoundOff = grandTotal - beforeRounding,
            GrandTotal = grandTotal,
        };
        _db.CreditNotes.Add(header);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = invoiceLines[request.Lines[i].SalesInvoiceLineId];
            line.ReturnedQty += request.Lines[i].Quantity;
            _db.CreditNoteLines.Add(new CreditNoteLine
            {
                CreditNoteId = header.Id,
                SalesInvoiceLineId = line.Id,
                Quantity = request.Lines[i].Quantity,
                Restocked = request.Lines[i].Restock,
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

    /// <summary>What earlier notes reversed of one invoice line.</summary>
    private sealed record Reversed(Guid Id, decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst);
}
