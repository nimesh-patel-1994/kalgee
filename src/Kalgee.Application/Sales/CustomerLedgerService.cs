using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// The customer ledger and the receivable ageing (REQ-044, TS-032 steps 5 and 6; named queries TS-032.Q1 and Q2). Read-only; the
/// tenant filter limits every query to the caller's company.
/// </summary>
public sealed class CustomerLedgerService
{
    private const int MaxRangeDays = 366;

    private const int DefaultRangeDays = 30;

    private const string CancelledStatus = "cancelled";

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public CustomerLedgerService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    /// <summary>
    /// TS-032.Q1: the opening balance is one sum per table before the range, the range is the invoices and receipts of the customer,
    /// each part served by its <c>company_id, customer_id, date</c> index. A cancelled invoice is listed with 0 (and so is the
    /// automatic receipt of a cancelled cash bill).
    /// shortcut(BE-089): the range (at most 366 days, one customer) is merged and paged in memory; upgrade with a SQL union and
    /// window when a customer has thousands of documents a year.
    /// </summary>
    public async Task<CustomerLedgerDto> LedgerAsync(Guid customerId, CustomerLedgerQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var to = query.ToDate ?? today;
        var from = query.FromDate ?? to.AddDays(-DefaultRangeDays);
        if (from > to)
        {
            throw new ValidationFailedException("fromDate", "fromDate cannot be after toDate.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            throw new ValidationFailedException("fromDate", "The range is at most 366 days.");
        }

        var customer = await _db.Customers.AsNoTracking().Where(c => c.Id == customerId).Select(c => new { c.Name }).FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();

        var opening = CustomerBalance.Receivable(
            await _db.SalesInvoices.AsNoTracking()
                .Where(i => i.CustomerId == customerId && i.Status == SalesInvoiceStatus.Issued && i.InvoiceDate < from)
                .SumAsync(i => (decimal?)i.GrandTotal, cancellationToken) ?? 0,
            await ReceivableBalances.Counted(_db).Where(r => r.CustomerId == customerId && r.ReceivedOn < from)
                .SumAsync(r => (decimal?)r.Amount, cancellationToken) ?? 0,
            await _db.CreditNotes.AsNoTracking().Where(n => n.CustomerId == customerId && n.NoteDate < from)
                .SumAsync(n => (decimal?)n.GrandTotal, cancellationToken) ?? 0);

        var documents = new List<(DateOnly Date, DateTimeOffset CreatedAt, Guid Id, CustomerLedgerDocumentType Type, string Number, PaymentMode? Mode, string? Status, decimal Debit, decimal Credit)>();
        foreach (var i in await _db.SalesInvoices.AsNoTracking().Where(i => i.CustomerId == customerId && i.InvoiceDate >= from && i.InvoiceDate <= to)
            .Select(i => new { i.InvoiceDate, i.CreatedAt, i.Id, i.Number, i.GrandTotal, i.Status }).ToListAsync(cancellationToken))
        {
            var cancelled = i.Status == SalesInvoiceStatus.Cancelled;
            documents.Add((i.InvoiceDate, i.CreatedAt, i.Id, CustomerLedgerDocumentType.Invoice, i.Number, null, cancelled ? CancelledStatus : null, cancelled ? 0 : i.GrandTotal, 0));
        }

        foreach (var r in await _db.CustomerReceipts.AsNoTracking().Where(r => r.CustomerId == customerId && r.ReceivedOn >= from && r.ReceivedOn <= to)
            .Select(r => new
            {
                r.ReceivedOn,
                r.CreatedAt,
                r.Id,
                r.Number,
                r.Mode,
                r.Amount,
                Void = r.SalesInvoiceId != null && _db.SalesInvoices.Any(i => i.Id == r.SalesInvoiceId && i.Status == SalesInvoiceStatus.Cancelled),
            }).ToListAsync(cancellationToken))
        {
            documents.Add((r.ReceivedOn, r.CreatedAt, r.Id, CustomerLedgerDocumentType.Receipt, r.Number, r.Mode, r.Void ? CancelledStatus : null, 0, r.Void ? 0 : r.Amount));
        }

        foreach (var n in await _db.CreditNotes.AsNoTracking().Where(n => n.CustomerId == customerId && n.NoteDate >= from && n.NoteDate <= to)
            .Select(n => new { n.NoteDate, n.CreatedAt, n.Id, n.Number, n.GrandTotal }).ToListAsync(cancellationToken))
        {
            documents.Add((n.NoteDate, n.CreatedAt, n.Id, CustomerLedgerDocumentType.CreditNote, n.Number, null, null, 0, n.GrandTotal));
        }

        var balance = opening;
        var entries = new List<CustomerLedgerEntryDto>(documents.Count);
        foreach (var d in documents.OrderBy(d => d.Date).ThenBy(d => d.CreatedAt).ThenBy(d => d.Id))
        {
            balance += d.Debit - d.Credit;
            entries.Add(new CustomerLedgerEntryDto(d.Date, d.Type, d.Id, d.Number, d.Debit, d.Credit, balance) { Mode = d.Mode, Status = d.Status });
        }

        return new CustomerLedgerDto(
            customerId, customer.Name, opening, balance, [.. entries.Skip(page.Skip).Take(page.PageSize)], page.Page, page.PageSize, entries.Count,
            (long)page.Page * page.PageSize < entries.Count);
    }

    /// <summary>
    /// TS-032.Q2: the open invoices (total − allocations ≠ 0) of every customer with their sums, and the unallocated amount of every
    /// receipt; row counts are small (NFR), so the buckets are built in memory by <see cref="ReceivableAgeing"/>.
    /// </summary>
    public async Task<ReceivableAgeingDto> AgeingAsync(AgeingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var asOf = query.AsOf ?? await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);

        // Everything as it stood at the end of asOf: later invoices and receipts are left out, and so is what was set against an invoice later.
        var zone = await CompanyCalendar.ZoneAsync(_db, CompanyId, cancellationToken);
        var invoices = await _db.SalesInvoices.AsNoTracking()
            .Where(i => i.CustomerId != null && i.Status == SalesInvoiceStatus.Issued && i.InvoiceDate <= asOf)
            .Select(i => new { i.Id, CustomerId = i.CustomerId!.Value, i.DueDate, i.GrandTotal })
            .ToListAsync(cancellationToken);
        var receipts = await ReceivableBalances.Counted(_db).Where(r => r.CustomerId != null && r.ReceivedOn <= asOf)
            .Select(r => new { r.Id, CustomerId = r.CustomerId!.Value, r.Amount }).ToListAsync(cancellationToken);
        var allocations = (await _db.ReceiptAllocations.AsNoTracking().Select(a => new { a.CustomerReceiptId, a.SalesInvoiceId, a.Amount, a.AllocatedAt }).ToListAsync(cancellationToken))
            .Where(a => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(a.AllocatedAt, zone).DateTime) <= asOf).ToList();
        var allocatedToInvoice = allocations.GroupBy(a => a.SalesInvoiceId).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        var allocatedFromReceipt = allocations.GroupBy(a => a.CustomerReceiptId).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        var creditedToInvoice = (await _db.CreditNotes.AsNoTracking().Where(n => n.NoteDate <= asOf)
            .GroupBy(n => n.SalesInvoiceId).Select(g => new { Id = g.Key, Sum = g.Sum(n => n.GrandTotal) }).ToListAsync(cancellationToken))
            .ToDictionary(x => x.Id, x => x.Sum);
        var open = invoices
            .Select(i => (i.CustomerId, i.DueDate, i.GrandTotal, Allocated: allocatedToInvoice.GetValueOrDefault(i.Id), Credited: creditedToInvoice.GetValueOrDefault(i.Id)))
            .Where(i => i.GrandTotal != i.Allocated + i.Credited).ToList();
        var advances = receipts.Select(r => (r.CustomerId, Left: r.Amount - allocatedFromReceipt.GetValueOrDefault(r.Id))).Where(r => r.Left > 0)
            .GroupBy(r => r.CustomerId).ToDictionary(g => g.Key, g => g.Sum(r => r.Left));

        var amounts = open.Select(i => i.CustomerId).Concat(advances.Keys).Distinct().Select(customerId =>
            (CustomerId: customerId,
             Amounts: ReceivableAgeing.Build(
                open.Where(i => i.CustomerId == customerId).Select(i => (i.DueDate, CustomerBalance.InvoiceOutstanding(i.GrandTotal, i.Allocated, i.Credited))),
                asOf,
                advances.GetValueOrDefault(customerId) + open.Where(i => i.CustomerId == customerId).Sum(i => CustomerBalance.InvoiceExcess(i.GrandTotal, i.Allocated, i.Credited))))).ToList();
        var customerIds = amounts.Select(a => a.CustomerId).ToList();
        var names = await _db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var rows = amounts.OrderBy(a => names[a.CustomerId], StringComparer.OrdinalIgnoreCase).ThenBy(a => a.CustomerId).ToList();

        var totals = rows.Aggregate(ReceivableAgeing.Empty, (sum, row) => sum.Plus(row.Amounts));
        return new ReceivableAgeingDto(
            asOf,
            Row(null, null, totals),
            [.. rows.Skip(page.Skip).Take(page.PageSize).Select(r => Row(r.CustomerId, names[r.CustomerId], r.Amounts))],
            page.Page,
            page.PageSize,
            rows.Count,
            (long)page.Page * page.PageSize < rows.Count);
    }

    private static ReceivableAgeingRowDto Row(Guid? customerId, string? name, AgeingAmounts a) =>
        new(customerId, name, a.NotDue, a.Days1To30, a.Days31To60, a.Days61To90, a.Over90, a.UnallocatedCredit, a.Net);
}
