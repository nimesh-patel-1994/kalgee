using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Reads of credit notes (TS-033 step 1); the tenant filter limits every query to the caller's company.</summary>
public sealed class CreditNoteQueryService
{
    private readonly IAppDbContext _db;

    public CreditNoteQueryService(IAppDbContext db) => _db = db;

    /// <summary>Newest first. Indexes: <c>ix_credit_notes_company_date</c>, <c>ix_credit_notes_company_customer_date</c>, <c>ix_credit_notes_company_invoice</c>.</summary>
    public async Task<PageResult<CreditNoteDto>> ListAsync(CreditNoteQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.CreditNotes.AsNoTracking();
        if (query.CustomerId is { } customerId)
        {
            rows = rows.Where(n => n.CustomerId == customerId);
        }

        if (query.SalesInvoiceId is { } invoiceId)
        {
            rows = rows.Where(n => n.SalesInvoiceId == invoiceId);
        }

        if (ContractEnums.Parse<InvoiceType>(query.InvoiceType, "invoiceType") is { } invoiceType)
        {
            rows = rows.Where(n => n.InvoiceType == invoiceType);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var notes = await rows.OrderByDescending(n => n.NoteDate).ThenByDescending(n => n.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<CreditNoteDto>.From(await ToDtosAsync(notes, cancellationToken), page, total);
    }

    public async Task<CreditNoteDto> GetAsync(Guid creditNoteId, CancellationToken cancellationToken)
    {
        var note = await _db.CreditNotes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == creditNoteId, cancellationToken) ?? throw new NotFoundException();
        return (await ToDtosAsync([note], cancellationToken))[0];
    }

    /// <summary>The notes with their lines and the invoice's own item names, batches and tax rates.</summary>
    private async Task<List<CreditNoteDto>> ToDtosAsync(List<CreditNote> notes, CancellationToken cancellationToken)
    {
        var noteIds = notes.Select(n => n.Id).ToList();
        var lines = await _db.CreditNoteLines.AsNoTracking().Where(l => noteIds.Contains(l.CreditNoteId)).OrderBy(l => l.Id).ToListAsync(cancellationToken);
        var invoiceLineIds = lines.Select(l => l.SalesInvoiceLineId).Distinct().ToList();
        var invoiceLines = await _db.SalesInvoiceLines.AsNoTracking().Where(l => invoiceLineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, cancellationToken);
        var invoiceIds = notes.Select(n => n.SalesInvoiceId).Distinct().ToList();
        var invoices = await _db.SalesInvoices.AsNoTracking().Where(i => invoiceIds.Contains(i.Id)).Select(i => new { i.Id, i.Number, i.BuyerName })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        return [.. notes.Select(n => new CreditNoteDto(
            n.Id, n.Number, n.SalesInvoiceId, invoices[n.SalesInvoiceId].Number, invoices[n.SalesInvoiceId].BuyerName, n.InvoiceType, n.NoteDate, n.Reason,
            n.SupplyType, n.TaxableTotal, n.CgstTotal, n.SgstTotal, n.IgstTotal, n.RoundOff, n.GrandTotal,
            [.. lines.Where(l => l.CreditNoteId == n.Id).Select(l =>
            {
                var invoiceLine = invoiceLines[l.SalesInvoiceLineId];
                return new CreditNoteLineDto(
                    invoiceLine.Id, invoiceLine.ItemName, invoiceLine.BatchNumber, l.Quantity, l.Restocked, l.Taxable,
                    new LineTaxDto(invoiceLine.IgstRate, invoiceLine.CgstRate, invoiceLine.SgstRate, l.CgstAmount, l.SgstAmount, l.IgstAmount));
            })])
        {
            CustomerId = n.CustomerId,
        })];
    }
}
