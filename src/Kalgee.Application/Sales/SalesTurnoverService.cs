using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Stock;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// Turnover so far in a financial year (TS-032 step 7, OQ-94): the taxable value of the issued invoices, charges included, without GST
/// and round-off, split B2B and B2C and by month. WB-3.4.1 adds brought-forward amounts and thresholds.
/// </summary>
public sealed class SalesTurnoverService
{
    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public SalesTurnoverService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    /// <summary>TS-032.Q3 on <c>ix_sales_invoices_company_date</c> and <c>ix_credit_notes_company_date</c>.</summary>
    public async Task<SalesTurnoverDto> GetAsync(string? financialYear, CancellationToken cancellationToken)
    {
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var year = financialYear?.Trim() is { Length: > 0 } given ? given : InvoiceNumber.FinancialYear(today);
        var start = StartOf(year);
        var end = start.AddYears(1);

        var rows = (await _db.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Issued && i.InvoiceDate >= start && i.InvoiceDate < end)
            .GroupBy(i => new { i.InvoiceType, i.InvoiceDate.Year, i.InvoiceDate.Month })
            .Select(g => new { g.Key.InvoiceType, g.Key.Year, g.Key.Month, Sum = g.Sum(i => i.TaxableTotal + i.ChargesTotal) })
            .ToListAsync(cancellationToken)).Select(r => new Part(r.InvoiceType, r.Year, r.Month, r.Sum)).ToList();
        // Credit notes take back the taxable value of what was returned; the charges of the invoice stay (OQ-95).
        var notes = (await _db.CreditNotes.AsNoTracking().Where(n => n.NoteDate >= start && n.NoteDate < end)
            .GroupBy(n => new { n.InvoiceType, n.NoteDate.Year, n.NoteDate.Month })
            .Select(g => new { g.Key.InvoiceType, g.Key.Year, g.Key.Month, Sum = g.Sum(n => n.TaxableTotal) })
            .ToListAsync(cancellationToken)).Select(n => new Part(n.InvoiceType, n.Year, n.Month, n.Sum)).ToList();

        var months = rows.Concat(notes).Select(p => (p.Year, p.Month)).Distinct().OrderBy(m => m.Year).ThenBy(m => m.Month)
            .Select(m => new TurnoverMonthDto(
                string.Create(CultureInfo.InvariantCulture, $"{m.Year:0000}-{m.Month:00}"),
                Net(Amounts(rows.Where(p => (p.Year, p.Month) == m)), Amounts(notes.Where(p => (p.Year, p.Month) == m)))))
            .ToList();
        var invoices = Amounts(rows);
        var creditNotes = Amounts(notes);
        return new SalesTurnoverDto(year, invoices, creditNotes, Net(invoices, creditNotes), months);
    }

    private sealed record Part(InvoiceType InvoiceType, int Year, int Month, decimal Sum);

    private static TurnoverAmountsDto Amounts(IEnumerable<Part> parts)
    {
        var list = parts.ToList();
        var b2b = list.Where(p => p.InvoiceType == InvoiceType.B2b).Sum(p => p.Sum);
        var b2c = list.Where(p => p.InvoiceType == InvoiceType.B2c).Sum(p => p.Sum);
        return new TurnoverAmountsDto(b2b, b2c, b2b + b2c);
    }

    private static TurnoverAmountsDto Net(TurnoverAmountsDto invoices, TurnoverAmountsDto creditNotes) =>
        new(invoices.B2b - creditNotes.B2b, invoices.B2c - creditNotes.B2c, invoices.Total - creditNotes.Total);

    /// <summary>The first day of a financial year written <c>2627</c>; 400 for anything that is not two following years.</summary>
    private static DateOnly StartOf(string year)
    {
        if (year.Length == 4 && year.All(char.IsAsciiDigit))
        {
            var first = int.Parse(year[..2], CultureInfo.InvariantCulture);
            var second = int.Parse(year[2..], CultureInfo.InvariantCulture);
            if (second == (first + 1) % 100)
            {
                return new DateOnly(2000 + first, 4, 1);
            }
        }

        throw new ValidationFailedException("financialYear", "Use the form 2627 for the year April 2026 to March 2027.");
    }
}
