using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// The supplier ledger and the payable ageing (REQ-040, TS-028 steps 5 and 6; named queries TS-028.Q1 and Q2). Read-only; the tenant
/// filter limits every query to the caller's company.
/// </summary>
public sealed class SupplierLedgerService
{
    private const int MaxRangeDays = 366;

    private const int DefaultRangeDays = 30;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public SupplierLedgerService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    /// <summary>
    /// TS-028.Q1: the opening balance is one sum per table before the range, the range is the bills, payments and debit notes of the
    /// supplier, each part served by its <c>company_id, supplier_id, date</c> index.
    /// shortcut(BE-080): the range (at most 366 days, one supplier) is merged and paged in memory; upgrade with a SQL union and window
    /// when a supplier has thousands of documents a year.
    /// </summary>
    public async Task<SupplierLedgerDto> LedgerAsync(Guid supplierId, SupplierLedgerQuery query, CancellationToken cancellationToken)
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

        var supplier = await _db.Suppliers.AsNoTracking().Where(s => s.Id == supplierId).Select(s => new { s.Name }).FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();

        var opening = SupplierBalance.Payable(
            await _db.PurchaseBills.AsNoTracking().Where(b => b.SupplierId == supplierId && b.BillDate < from).SumAsync(b => (decimal?)b.GrandTotal, cancellationToken) ?? 0,
            await _db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == supplierId && p.PaidOn < from).SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0,
            await _db.DebitNotes.AsNoTracking().Where(n => n.SupplierId == supplierId && n.NoteDate < from).SumAsync(n => (decimal?)n.GrandTotal, cancellationToken) ?? 0);

        var documents = new List<(DateOnly Date, DateTimeOffset CreatedAt, Guid Id, LedgerDocumentType Type, string Number, string? Reference, decimal Debit, decimal Credit)>();
        foreach (var b in await _db.PurchaseBills.AsNoTracking().Where(b => b.SupplierId == supplierId && b.BillDate >= from && b.BillDate <= to)
            .Select(b => new { b.BillDate, b.CreatedAt, b.Id, b.Number, b.SupplierBillNumber, b.GrandTotal }).ToListAsync(cancellationToken))
        {
            documents.Add((b.BillDate, b.CreatedAt, b.Id, LedgerDocumentType.Bill, b.Number, b.SupplierBillNumber, 0, b.GrandTotal));
        }

        foreach (var p in await _db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == supplierId && p.PaidOn >= from && p.PaidOn <= to)
            .Select(p => new { p.PaidOn, p.CreatedAt, p.Id, p.Number, p.Reference, p.Amount }).ToListAsync(cancellationToken))
        {
            documents.Add((p.PaidOn, p.CreatedAt, p.Id, LedgerDocumentType.Payment, p.Number, p.Reference, p.Amount, 0));
        }

        foreach (var n in await _db.DebitNotes.AsNoTracking().Where(n => n.SupplierId == supplierId && n.NoteDate >= from && n.NoteDate <= to)
            .Select(n => new { n.NoteDate, n.CreatedAt, n.Id, n.Number, n.GrandTotal }).ToListAsync(cancellationToken))
        {
            documents.Add((n.NoteDate, n.CreatedAt, n.Id, LedgerDocumentType.DebitNote, n.Number, null, n.GrandTotal, 0));
        }

        var balance = opening;
        var entries = new List<LedgerEntryDto>(documents.Count);
        foreach (var d in documents.OrderBy(d => d.Date).ThenBy(d => d.CreatedAt).ThenBy(d => d.Id))
        {
            balance += d.Credit - d.Debit;
            entries.Add(new LedgerEntryDto(d.Date, d.Type, d.Id, d.Number, d.Debit, d.Credit, balance) { Reference = d.Reference });
        }

        return new SupplierLedgerDto(
            supplierId, supplier.Name, opening, balance, [.. entries.Skip(page.Skip).Take(page.PageSize)], page.Page, page.PageSize, entries.Count,
            (long)page.Page * page.PageSize < entries.Count);
    }

    /// <summary>
    /// TS-028.Q2: the open bills (total − allocations − debit notes ≠ 0) of every supplier with their sums, and the unallocated amount
    /// of every payment; row counts are small (≤ 60 suppliers, NFR), so the buckets are built in memory by <see cref="PayableAgeing"/>.
    /// </summary>
    public async Task<PayableAgeingDto> AgeingAsync(AgeingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var asOf = query.AsOf ?? await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);

        var bills = await _db.PurchaseBills.AsNoTracking()
            .Select(b => new
            {
                b.SupplierId,
                b.DueDate,
                b.GrandTotal,
                Allocated = _db.PaymentAllocations.Where(a => a.PurchaseBillId == b.Id).Sum(a => (decimal?)a.Amount) ?? 0,
                Notes = _db.DebitNotes.Where(n => n.PurchaseBillId == b.Id).Sum(n => (decimal?)n.GrandTotal) ?? 0,
            })
            .Where(b => b.GrandTotal != b.Allocated + b.Notes)
            .ToListAsync(cancellationToken);
        var advances = await _db.SupplierPayments.AsNoTracking().Where(p => p.AllocatedAmount < p.Amount)
            .GroupBy(p => p.SupplierId).Select(g => new { SupplierId = g.Key, Sum = g.Sum(p => p.Amount - p.AllocatedAmount) })
            .ToDictionaryAsync(x => x.SupplierId, x => x.Sum, cancellationToken);

        var amounts = bills.Select(b => b.SupplierId).Concat(advances.Keys).Distinct().Select(supplierId =>
            (SupplierId: supplierId,
             Amounts: PayableAgeing.Build(
                bills.Where(b => b.SupplierId == supplierId).Select(b => (b.DueDate, SupplierBalance.BillOutstanding(b.GrandTotal, b.Allocated, b.Notes))),
                asOf,
                advances.GetValueOrDefault(supplierId) + bills.Where(b => b.SupplierId == supplierId).Sum(b => SupplierBalance.BillExcess(b.GrandTotal, b.Allocated, b.Notes))))).ToList();
        var supplierIds = amounts.Select(a => a.SupplierId).ToList();
        var names = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var rows = amounts.OrderBy(a => names[a.SupplierId], StringComparer.OrdinalIgnoreCase).ThenBy(a => a.SupplierId).ToList();

        var totals = rows.Aggregate(PayableAgeing.Empty, (sum, row) => sum.Plus(row.Amounts));
        return new PayableAgeingDto(
            asOf,
            Row(null, null, totals),
            [.. rows.Skip(page.Skip).Take(page.PageSize).Select(r => Row(r.SupplierId, names[r.SupplierId], r.Amounts))],
            page.Page,
            page.PageSize,
            rows.Count,
            (long)page.Page * page.PageSize < rows.Count);
    }

    private static AgeingRowDto Row(Guid? supplierId, string? name, AgeingAmounts a) =>
        new(supplierId, name, a.NotDue, a.Days1To30, a.Days31To60, a.Days61To90, a.Over90, a.UnallocatedCredit, a.Net);
}
