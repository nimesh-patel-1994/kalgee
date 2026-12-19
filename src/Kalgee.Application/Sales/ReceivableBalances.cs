using Kalgee.Application.Common;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>What was set against invoices so far and what customers owe (TS-032 step 4). Read fresh, never tracked.</summary>
internal static class ReceivableBalances
{
    /// <summary>Σ allocations per invoice; an invoice without one has no entry. Index <c>ix_receipt_allocations_company_invoice</c>.</summary>
    public static async Task<Dictionary<Guid, decimal>> AllocatedAsync(IAppDbContext db, IReadOnlyCollection<Guid> salesInvoiceIds, CancellationToken cancellationToken) =>
        await db.ReceiptAllocations.AsNoTracking().Where(a => salesInvoiceIds.Contains(a.SalesInvoiceId))
            .GroupBy(a => a.SalesInvoiceId).Select(g => new { Id = g.Key, Sum = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);

    /// <summary>Σ credit notes per invoice (TS-033); an invoice without one has no entry. Index <c>ix_credit_notes_company_invoice</c>.</summary>
    public static async Task<Dictionary<Guid, decimal>> CreditedAsync(IAppDbContext db, IReadOnlyCollection<Guid> salesInvoiceIds, CancellationToken cancellationToken) =>
        await db.CreditNotes.AsNoTracking().Where(n => salesInvoiceIds.Contains(n.SalesInvoiceId))
            .GroupBy(n => n.SalesInvoiceId).Select(g => new { Id = g.Key, Sum = g.Sum(n => n.GrandTotal) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);

    /// <summary>
    /// The receipts that count: the automatic receipt of a cash bill that was cancelled is void with its invoice (the money went back at
    /// the counter; cash refunds are Release 2).
    /// </summary>
    public static IQueryable<CustomerReceipt> Counted(IAppDbContext db) =>
        db.CustomerReceipts.AsNoTracking().Where(r => r.SalesInvoiceId == null
            || db.SalesInvoices.Any(i => i.Id == r.SalesInvoiceId && i.Status == SalesInvoiceStatus.Issued));

    /// <summary>Σ issued invoices − Σ counted receipts − Σ credit notes per customer (positive = receivable); a customer without documents has no entry.</summary>
    public static async Task<Dictionary<Guid, decimal>> ReceivablesAsync(IAppDbContext db, IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken)
    {
        var invoices = await db.SalesInvoices.AsNoTracking()
            .Where(i => i.CustomerId != null && customerIds.Contains(i.CustomerId.Value) && i.Status == SalesInvoiceStatus.Issued)
            .GroupBy(i => i.CustomerId!.Value).Select(g => new { Id = g.Key, Sum = g.Sum(i => i.GrandTotal) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);
        var receipts = await Counted(db).Where(r => r.CustomerId != null && customerIds.Contains(r.CustomerId.Value))
            .GroupBy(r => r.CustomerId!.Value).Select(g => new { Id = g.Key, Sum = g.Sum(r => r.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);
        var creditNotes = await db.CreditNotes.AsNoTracking().Where(n => n.CustomerId != null && customerIds.Contains(n.CustomerId.Value))
            .GroupBy(n => n.CustomerId!.Value).Select(g => new { Id = g.Key, Sum = g.Sum(n => n.GrandTotal) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);
        return invoices.Keys.Concat(receipts.Keys).Concat(creditNotes.Keys).Distinct()
            .ToDictionary(id => id, id => CustomerBalance.Receivable(invoices.GetValueOrDefault(id), receipts.GetValueOrDefault(id), creditNotes.GetValueOrDefault(id)));
    }
}
