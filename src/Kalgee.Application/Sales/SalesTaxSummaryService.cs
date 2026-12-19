using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Contract schema <c>SalesTaxAmounts</c>: the count and the money of one group of documents.</summary>
public sealed record SalesTaxAmountsDto(int Count, decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst, decimal Total);

/// <summary>Contract schema <c>SalesTaxNet</c>: invoices less credit notes, the money only (a count of the difference means nothing).</summary>
public sealed record SalesTaxNetDto(decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst, decimal Total);

public sealed record SalesTaxRowDto(InvoiceType InvoiceType, SalesTaxAmountsDto Invoices, SalesTaxAmountsDto CreditNotes, SalesTaxNetDto Net);

public sealed record SalesTaxSummaryDto(DateOnly FromDate, DateOnly ToDate, IReadOnlyList<SalesTaxRowDto> Rows, SalesTaxNetDto Total, int CancelledCount);

/// <summary>
/// The output tax of a period with B2B and B2C totalled apart (REQ-045 AC 2, TS-033 step 5, named query TS-033.Q1): issued invoices by
/// invoice date, credit notes by note date, each a grouped sum on the company's date indexes. Cancelled invoices are left out and counted.
/// </summary>
public sealed class SalesTaxSummaryService
{
    private const int MaxRangeDays = 366;

    private readonly IAppDbContext _db;

    public SalesTaxSummaryService(IAppDbContext db) => _db = db;

    public async Task<SalesTaxSummaryDto> GetAsync(DateOnly? fromDate, DateOnly? toDate, CancellationToken cancellationToken)
    {
        if (fromDate is null)
        {
            throw new ValidationFailedException("fromDate", "fromDate is required.");
        }

        if (toDate is null)
        {
            throw new ValidationFailedException("toDate", "toDate is required.");
        }

        var (from, to) = (fromDate.Value, toDate.Value);
        if (from > to)
        {
            throw new ValidationFailedException("fromDate", "fromDate cannot be after toDate.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            throw new ValidationFailedException("fromDate", "The range is at most 366 days.");
        }

        var invoices = (await _db.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Issued && i.InvoiceDate >= from && i.InvoiceDate <= to)
            .GroupBy(i => i.InvoiceType)
            .Select(g => new Sums(g.Key, g.Count(), g.Sum(i => i.TaxableTotal + i.ChargesTotal), g.Sum(i => i.CgstTotal), g.Sum(i => i.SgstTotal), g.Sum(i => i.IgstTotal), g.Sum(i => i.GrandTotal)))
            .ToListAsync(cancellationToken)).ToDictionary(s => s.Type);
        var notes = (await _db.CreditNotes.AsNoTracking()
            .Where(n => n.NoteDate >= from && n.NoteDate <= to)
            .GroupBy(n => n.InvoiceType)
            .Select(g => new Sums(g.Key, g.Count(), g.Sum(n => n.TaxableTotal), g.Sum(n => n.CgstTotal), g.Sum(n => n.SgstTotal), g.Sum(n => n.IgstTotal), g.Sum(n => n.GrandTotal)))
            .ToListAsync(cancellationToken)).ToDictionary(s => s.Type);
        var cancelled = await _db.SalesInvoices.AsNoTracking()
            .CountAsync(i => i.Status == SalesInvoiceStatus.Cancelled && i.InvoiceDate >= from && i.InvoiceDate <= to, cancellationToken);

        var rows = new[] { InvoiceType.B2b, InvoiceType.B2c }.Select(type =>
        {
            var sold = invoices.GetValueOrDefault(type) ?? Sums.None(type);
            var returned = notes.GetValueOrDefault(type) ?? Sums.None(type);
            return new SalesTaxRowDto(type, sold.ToDto(), returned.ToDto(), Net(sold, returned));
        }).ToList();
        var total = new SalesTaxNetDto(
            rows.Sum(r => r.Net.Taxable), rows.Sum(r => r.Net.Cgst), rows.Sum(r => r.Net.Sgst), rows.Sum(r => r.Net.Igst), rows.Sum(r => r.Net.Total));
        return new SalesTaxSummaryDto(from, to, rows, total, cancelled);
    }

    /// <summary>The money of the invoices less that of the credit notes.</summary>
    private static SalesTaxNetDto Net(Sums sold, Sums returned) =>
        new(sold.Taxable - returned.Taxable, sold.Cgst - returned.Cgst, sold.Sgst - returned.Sgst, sold.Igst - returned.Igst, sold.Total - returned.Total);

    private sealed record Sums(InvoiceType Type, int Count, decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst, decimal Total)
    {
        public static Sums None(InvoiceType type) => new(type, 0, 0, 0, 0, 0, 0);

        public SalesTaxAmountsDto ToDto() => new(Count, Taxable, Cgst, Sgst, Igst, Total);
    }
}
