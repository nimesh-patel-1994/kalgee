using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Purchasing;

namespace Kalgee.Application.Sales;

/// <summary>
/// The document row locks of the receivables (SD-106, TS-032): the invoices first, in id order, then the receipt, then the number
/// series. A request that waits longer than the lock timeout is told to try again (409 <c>stock-busy</c>).
/// </summary>
internal static class ReceivableLocks
{
    /// <summary>404 unless the company has every one of the invoices.</summary>
    public static async Task InvoicesAsync(IAppDbContext db, Guid companyId, IReadOnlyCollection<Guid> salesInvoiceIds, CancellationToken cancellationToken)
    {
        try
        {
            if (await db.LockSalesInvoicesAsync(companyId, salesInvoiceIds, cancellationToken) != salesInvoiceIds.Count)
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            throw PurchaseOrderLock.Busy("The invoice is being changed by another request. Try again.");
        }
    }

    /// <summary>404 unless the company has the challan; the row is then held until the transaction ends (TS-033).</summary>
    public static async Task ChallanAsync(IAppDbContext db, Guid companyId, Guid deliveryChallanId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await db.LockDeliveryChallanAsync(companyId, deliveryChallanId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            throw PurchaseOrderLock.Busy("The delivery challan is being changed by another request. Try again.");
        }
    }

    public static async Task ReceiptAsync(IAppDbContext db, Guid companyId, Guid customerReceiptId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await db.LockCustomerReceiptAsync(companyId, customerReceiptId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (PurchaseOrderLock.IsLockTimeout(ex))
        {
            throw PurchaseOrderLock.Busy("The receipt is being changed by another request. Try again.");
        }
    }
}
