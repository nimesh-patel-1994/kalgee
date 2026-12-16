using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// The document row locks of the payables (SD-106, TS-025 shared rules): the bills first, in id order, then the payment, then the
/// engine's items. A request that waits longer than the lock timeout is told to try again (409 <c>stock-busy</c>).
/// </summary>
internal static class PayableLocks
{
    /// <summary>404 unless the company has every one of the bills.</summary>
    public static async Task BillsAsync(IAppDbContext db, Guid companyId, IReadOnlyCollection<Guid> purchaseBillIds, CancellationToken cancellationToken)
    {
        try
        {
            if (await db.LockPurchaseBillsAsync(companyId, purchaseBillIds, cancellationToken) != purchaseBillIds.Count)
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            throw PurchaseOrderLock.Busy("The bill is being changed by another request. Try again.");
        }
    }

    public static async Task PaymentAsync(IAppDbContext db, Guid companyId, Guid supplierPaymentId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await db.LockSupplierPaymentAsync(companyId, supplierPaymentId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            throw PurchaseOrderLock.Busy("The payment is being changed by another request. Try again.");
        }
    }
}
