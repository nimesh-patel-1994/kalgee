using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Reads of customer receipts with their allocations (TS-032 step 1); the tenant filter limits every query to the company.</summary>
public sealed class CustomerReceiptQueryService
{
    private readonly IAppDbContext _db;

    public CustomerReceiptQueryService(IAppDbContext db) => _db = db;

    /// <summary>Newest first. Index: <c>ix_customer_receipts_company_customer_date</c>; by invoice: <c>ix_receipt_allocations_company_invoice</c>.</summary>
    public async Task<PageResult<CustomerReceiptDto>> ListAsync(CustomerReceiptQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.CustomerReceipts.AsNoTracking();
        if (query.CustomerId is { } customerId)
        {
            rows = rows.Where(r => r.CustomerId == customerId);
        }

        if (query.SalesInvoiceId is { } invoiceId)
        {
            rows = rows.Where(r => r.SalesInvoiceId == invoiceId || _db.ReceiptAllocations.Any(a => a.CustomerReceiptId == r.Id && a.SalesInvoiceId == invoiceId));
        }

        if (query.UnallocatedOnly == true)
        {
            rows = rows.Where(r => r.AllocatedAmount < r.Amount);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var receipts = await rows.OrderByDescending(r => r.ReceivedOn).ThenByDescending(r => r.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<CustomerReceiptDto>.From(await ToDtosAsync(receipts, cancellationToken), page, total);
    }

    public async Task<CustomerReceiptDto> GetAsync(Guid customerReceiptId, CancellationToken cancellationToken)
    {
        var receipt = await _db.CustomerReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == customerReceiptId, cancellationToken)
            ?? throw new NotFoundException();
        return (await ToDtosAsync([receipt], cancellationToken))[0];
    }

    internal async Task<List<CustomerReceiptDto>> ToDtosAsync(List<CustomerReceipt> receipts, CancellationToken cancellationToken)
    {
        var ids = receipts.Select(r => r.Id).ToList();
        var allocations = await _db.ReceiptAllocations.AsNoTracking().Where(a => ids.Contains(a.CustomerReceiptId))
            .OrderBy(a => a.AllocatedAt).ThenBy(a => a.Id).ToListAsync(cancellationToken);
        var invoiceIds = allocations.Select(a => a.SalesInvoiceId).Distinct().ToList();
        var invoices = await _db.SalesInvoices.AsNoTracking().Where(i => invoiceIds.Contains(i.Id)).Select(i => new { i.Id, i.Number })
            .ToDictionaryAsync(i => i.Id, i => i.Number, cancellationToken);
        var customerIds = receipts.Where(r => r.CustomerId != null).Select(r => r.CustomerId!.Value).Distinct().ToList();
        var customers = await _db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var ownInvoiceIds = receipts.Where(r => r.SalesInvoiceId != null).Select(r => r.SalesInvoiceId!.Value).Distinct().ToList();
        var cancelled = (await _db.SalesInvoices.AsNoTracking().Where(i => ownInvoiceIds.Contains(i.Id) && i.Status == SalesInvoiceStatus.Cancelled)
            .Select(i => i.Id).ToListAsync(cancellationToken)).ToHashSet();
        return [.. receipts.Select(r => new CustomerReceiptDto(
            r.Id, r.Number, r.SalesInvoiceId is { } own && cancelled.Contains(own) ? CustomerReceiptStatus.Void : CustomerReceiptStatus.Active, r.ReceivedOn, r.Amount, r.Mode, r.AllocatedAmount, r.UnallocatedAmount,
            [.. allocations.Where(a => a.CustomerReceiptId == r.Id).Select(a => new ReceiptAllocationDto(a.SalesInvoiceId, invoices[a.SalesInvoiceId], a.Amount, a.AllocatedAt))])
        {
            CustomerId = r.CustomerId,
            CustomerName = r.CustomerId is { } id ? customers[id] : null,
            SalesInvoiceId = r.SalesInvoiceId,
            Reference = r.Reference,
            Note = r.Note,
        })];
    }
}
