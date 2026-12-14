using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Stock;

namespace Kalgee.Application.Purchasing;

/// <summary>The document row lock of a purchase order (SD-106): taken first, before its lines are read and before the items.</summary>
internal static class PurchaseOrderLock
{
    private const string LockNotAvailable = "55P03";

    /// <summary>404 when the company has no such order, 409 <c>stock-busy</c> when another request holds it too long.</summary>
    public static async Task AcquireAsync(IAppDbContext db, Guid companyId, Guid purchaseOrderId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await db.LockPurchaseOrderAsync(companyId, purchaseOrderId, cancellationToken))
            {
                throw new NotFoundException();
            }
        }
        catch (DbException ex) when (ex.SqlState == LockNotAvailable)
        {
            throw Busy("The order is being changed by another request. Try again.");
        }
    }

    public static ConflictException Busy(string message) => new(StockProblemCodes.StockBusy, message) { RetryAfterSeconds = 1 };

    public static bool IsLockTimeout(DbException ex) => ex.SqlState == LockNotAvailable;
}
