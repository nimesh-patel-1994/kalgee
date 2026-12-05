using Kalgee.Application.Common;
using Kalgee.Domain.Billing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

public sealed record PaidRevenue(DateOnly IssueDate, Guid PlanId, decimal TaxableValue);

/// <summary>
/// Revenue (TS-011 step 3): the taxable value of paid invoices, by issue date, under the plan the subscription had when the invoice
/// was made. Invoices of deleted companies count: the money was received.
/// </summary>
[AllowCrossTenantQuery("Platform figures for the Super Admin: paid invoices and subscription history of all companies.")]
public sealed class RevenueReader
{
    private readonly IAppDbContext _db;

    public RevenueReader(IAppDbContext db)
    {
        _db = db;
    }

    // shortcut(BE-029): the invoices of the range and the history of their subscriptions are added up in memory; upgrade to SQL
    // aggregates when the dashboard is measured slow.
    public async Task<IReadOnlyList<PaidRevenue>> PaidAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var paid = _db.SubscriptionInvoices.IgnoreQueryFilters()
            .Where(i => i.Status == InvoiceStatus.Paid && i.IssueDate >= from && i.IssueDate <= to);
        var invoices = await paid.AsNoTracking()
            .Select(i => new { i.SubscriptionId, i.IssueDate, i.CreatedAt, i.TaxableValue })
            .ToListAsync(cancellationToken);
        var history = await SubscriptionState.ReadAsync(
            _db.SubscriptionEvents.IgnoreQueryFilters().Where(e => paid.Any(i => i.SubscriptionId == e.SubscriptionId)), cancellationToken);
        return [.. invoices.Select(i => new PaidRevenue(
            i.IssueDate,
            (history[i.SubscriptionId].LastOrDefault(s => s.At <= i.CreatedAt) ?? history[i.SubscriptionId].First()).PlanId,
            i.TaxableValue))];
    }
}
