using Kalgee.Application.Common;
using Kalgee.Domain.Purchasing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>What was set against bills so far: allocations of payments and debit notes (TS-028 step 4). Read fresh, never tracked.</summary>
internal static class PayableBalances
{
    public sealed record Settled(decimal Allocated, decimal DebitNotes)
    {
        public static readonly Settled None = new(0, 0);
    }

    /// <summary>
    /// The sums per bill; a bill with neither has no entry. Indexes: <c>ix_payment_allocations_company_bill</c>,
    /// <c>ix_debit_notes_company_bill</c>.
    /// </summary>
    public static async Task<Dictionary<Guid, Settled>> ForBillsAsync(IAppDbContext db, IReadOnlyCollection<Guid> purchaseBillIds, CancellationToken cancellationToken)
    {
        var allocated = await db.PaymentAllocations.AsNoTracking().Where(a => purchaseBillIds.Contains(a.PurchaseBillId))
            .GroupBy(a => a.PurchaseBillId).Select(g => new { Id = g.Key, Sum = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);
        var notes = await db.DebitNotes.AsNoTracking().Where(n => purchaseBillIds.Contains(n.PurchaseBillId))
            .GroupBy(n => n.PurchaseBillId).Select(g => new { Id = g.Key, Sum = g.Sum(n => n.GrandTotal) })
            .ToDictionaryAsync(x => x.Id, x => x.Sum, cancellationToken);
        return allocated.Keys.Concat(notes.Keys).Distinct()
            .ToDictionary(id => id, id => new Settled(allocated.GetValueOrDefault(id), notes.GetValueOrDefault(id)));
    }

    /// <summary>What the bill still owes; a bill without entry has nothing set against it.</summary>
    public static decimal OutstandingOf(this Dictionary<Guid, Settled> settled, Guid purchaseBillId, decimal total)
    {
        var done = settled.GetValueOrDefault(purchaseBillId, Settled.None);
        return SupplierBalance.BillOutstanding(total, done.Allocated, done.DebitNotes);
    }
}
