using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>
/// Payments to suppliers and their allocation to bills (REQ-040, TS-028 steps 2 and 3, SEC-BE-024): the bills named are locked in id
/// order, then the payment; each allocation is checked against what the bill still owes, then the sum against what the payment still
/// holds. A payment is never edited or deleted; allocations are only added.
/// </summary>
public sealed class SupplierPaymentService
{
    private readonly IAppDbContext _db;
    private readonly SupplierPaymentQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public SupplierPaymentService(
        IAppDbContext db,
        SupplierPaymentQueryService queries,
        DocumentNumberService numbers,
        RequestContext request,
        IClock clock,
        IIdempotencyContext idempotency)
    {
        _db = db;
        _queries = queries;
        _numbers = numbers;
        _request = request;
        _clock = clock;
        _idempotency = idempotency;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<SupplierPaymentDto> CreateAsync(SupplierPaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var paidOn = request.PaidOn ?? today;
        if (paidOn > today)
        {
            throw new ValidationFailedException("paidOn", "The payment date cannot be in the future.");
        }

        var supplier = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SupplierId, cancellationToken)
            ?? throw new NotFoundException();
        var allocations = request.Allocations ?? [];

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await EnsureAllocatableAsync(supplier.Id, allocations, request.Amount, cancellationToken);
        var number = await _numbers.NextAsync(DocumentNumberService.SupplierPayment, CompanyId, paidOn, _clock.UtcNow, cancellationToken);
        var payment = new SupplierPayment
        {
            Number = number,
            SupplierId = supplier.Id,
            PaidOn = paidOn,
            Amount = request.Amount,
            Mode = request.Mode,
            Reference = request.Reference.TrimToNull(),
            Note = request.Note.TrimToNull(),
            AllocatedAmount = allocations.Sum(a => a.Amount),
        };
        _db.SupplierPayments.Add(payment);
        AddAllocations(payment.Id, allocations);

        await _db.SaveChangesAsync(cancellationToken);
        var dto = (await _queries.ToDtosAsync([payment], cancellationToken))[0];
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Settles more bills of the payment's supplier from what the payment has not allocated yet (the advance).</summary>
    public async Task<SupplierPaymentDto> AllocateAsync(Guid supplierPaymentId, AllocationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplierId = await _db.SupplierPayments.AsNoTracking().Where(p => p.Id == supplierPaymentId).Select(p => (Guid?)p.SupplierId)
            .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // The bills first, then the payment: the same order as a new payment takes them, so the two cannot deadlock.
        await EnsureAllocatableAsync(supplierId, request.Allocations, null, cancellationToken);
        // The payment row lock must stay before the UnallocatedAmount read below.
        await PayableLocks.PaymentAsync(_db, CompanyId, supplierPaymentId, cancellationToken);
        var payment = await _db.SupplierPayments.FirstAsync(p => p.Id == supplierPaymentId, cancellationToken);
        var added = request.Allocations.Sum(a => a.Amount);
        if (added > payment.UnallocatedAmount)
        {
            throw ExceedsPayment(payment.UnallocatedAmount, added);
        }

        payment.AllocatedAmount += added;
        AddAllocations(payment.Id, request.Allocations);

        await _db.SaveChangesAsync(cancellationToken);
        var dto = (await _queries.ToDtosAsync([payment], cancellationToken))[0];
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    private static BusinessRuleException ExceedsPayment(decimal available, decimal requested) =>
        new(PurchasingProblemCodes.AllocationExceedsPayment, "The allocations are more than the unallocated amount of the payment.")
        {
            Extensions = new Dictionary<string, object> { ["unallocated"] = available, ["requested"] = requested },
        };

    private void AddAllocations(Guid supplierPaymentId, IReadOnlyList<AllocationWriteRequest> allocations)
    {
        var now = _clock.UtcNow;
        foreach (var allocation in allocations)
        {
            _db.PaymentAllocations.Add(new PaymentAllocation
            {
                SupplierPaymentId = supplierPaymentId,
                PurchaseBillId = allocation.PurchaseBillId,
                Amount = allocation.Amount,
                AllocatedAt = now,
            });
        }
    }

    /// <summary>
    /// Locks the bills (404 for one of another company), refuses another supplier's bill and an allocation above what its bill owes, and,
    /// for a new payment, the sum above its amount. Under the locks, so the outstanding it reads is final for this transaction.
    /// </summary>
    private async Task EnsureAllocatableAsync(
        Guid supplierId, IReadOnlyList<AllocationWriteRequest> allocations, decimal? paymentAmount, CancellationToken cancellationToken)
    {
        if (allocations.Count == 0)
        {
            return;
        }

        var billIds = allocations.Select(a => a.PurchaseBillId).Distinct().Order().ToList();
        await PayableLocks.BillsAsync(_db, CompanyId, billIds, cancellationToken);
        var bills = await _db.PurchaseBills.AsNoTracking().Where(b => billIds.Contains(b.Id)).Select(b => new { b.Id, b.SupplierId, b.GrandTotal })
            .ToDictionaryAsync(b => b.Id, cancellationToken);
        if (bills.Values.Any(b => b.SupplierId != supplierId))
        {
            throw new BusinessRuleException(PurchasingProblemCodes.AllocationSupplierMismatch, "A bill belongs to another supplier.");
        }

        var settled = await PayableBalances.ForBillsAsync(_db, billIds, cancellationToken);
        foreach (var allocation in allocations)
        {
            var bill = bills[allocation.PurchaseBillId];
            var done = settled.GetValueOrDefault(bill.Id, PayableBalances.Settled.None);
            var outstanding = SupplierBalance.BillOutstanding(bill.GrandTotal, done.Allocated, done.DebitNotes);
            if (allocation.Amount > outstanding)
            {
                throw new BusinessRuleException(PurchasingProblemCodes.AllocationExceedsOutstanding, "More than the bill still owes.")
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["purchaseBillId"] = bill.Id,
                        ["outstanding"] = outstanding,
                        ["requested"] = allocation.Amount,
                    },
                };
            }
        }

        if (paymentAmount is { } amount && allocations.Sum(a => a.Amount) > amount)
        {
            throw ExceedsPayment(amount, allocations.Sum(a => a.Amount));
        }
    }
}
