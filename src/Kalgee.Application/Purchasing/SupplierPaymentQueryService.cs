using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Purchasing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Reads of supplier payments with their allocations (TS-028 step 2); the tenant filter limits every query to the company.</summary>
public sealed class SupplierPaymentQueryService
{
    private readonly IAppDbContext _db;

    public SupplierPaymentQueryService(IAppDbContext db) => _db = db;

    /// <summary>Newest first. Index: <c>ix_supplier_payments_company_supplier_date</c>.</summary>
    public async Task<PageResult<SupplierPaymentDto>> ListAsync(SupplierPaymentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var rows = _db.SupplierPayments.AsNoTracking();
        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(p => p.SupplierId == supplierId);
        }

        if (query.UnallocatedOnly == true)
        {
            rows = rows.Where(p => p.AllocatedAmount < p.Amount);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var payments = await rows.OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<SupplierPaymentDto>.From(await ToDtosAsync(payments, cancellationToken), page, total);
    }

    public async Task<SupplierPaymentDto> GetAsync(Guid supplierPaymentId, CancellationToken cancellationToken)
    {
        var payment = await _db.SupplierPayments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == supplierPaymentId, cancellationToken)
            ?? throw new NotFoundException();
        return (await ToDtosAsync([payment], cancellationToken))[0];
    }

    internal async Task<List<SupplierPaymentDto>> ToDtosAsync(List<SupplierPayment> payments, CancellationToken cancellationToken)
    {
        var ids = payments.Select(p => p.Id).ToList();
        var allocations = await _db.PaymentAllocations.AsNoTracking().Where(a => ids.Contains(a.SupplierPaymentId))
            .OrderBy(a => a.AllocatedAt).ThenBy(a => a.Id).ToListAsync(cancellationToken);
        var billIds = allocations.Select(a => a.PurchaseBillId).Distinct().ToList();
        var bills = await _db.PurchaseBills.AsNoTracking().Where(b => billIds.Contains(b.Id)).Select(b => new { b.Id, b.Number })
            .ToDictionaryAsync(b => b.Id, b => b.Number, cancellationToken);
        var supplierIds = payments.Select(p => p.SupplierId).Distinct().ToList();
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return [.. payments.Select(p => new SupplierPaymentDto(
            p.Id, p.Number, p.SupplierId, suppliers[p.SupplierId], p.PaidOn, p.Amount, p.Mode, p.AllocatedAmount, p.UnallocatedAmount,
            [.. allocations.Where(a => a.SupplierPaymentId == p.Id).Select(a => new PaymentAllocationDto(a.PurchaseBillId, bills[a.PurchaseBillId], a.Amount, a.AllocatedAt))])
        {
            Reference = p.Reference,
            Note = p.Note,
        })];
    }
}
