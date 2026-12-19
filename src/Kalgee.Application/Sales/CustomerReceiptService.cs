using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// Receipts from customers and their allocation to invoices (REQ-044, TS-032 steps 1 and 3, SEC-BE-026, SEC-BE-027): the invoices
/// named are locked in id order, then the receipt, then the number; each allocation is checked against what its invoice still owes,
/// then the sum against what the receipt still holds. A receipt is never edited or deleted; allocations are only added.
/// </summary>
public sealed class CustomerReceiptService
{
    private readonly IAppDbContext _db;
    private readonly CustomerReceiptQueryService _queries;
    private readonly DocumentNumberService _numbers;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IIdempotencyContext _idempotency;

    public CustomerReceiptService(
        IAppDbContext db,
        CustomerReceiptQueryService queries,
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

    public async Task<CustomerReceiptDto> CreateAsync(CustomerReceiptRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, _clock.UtcNow, cancellationToken);
        var receivedOn = request.ReceivedOn ?? today;
        if (receivedOn > today)
        {
            throw new ValidationFailedException("receivedOn", "The receipt date cannot be in the future.");
        }

        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken)
            ?? throw new NotFoundException();
        if (!customer.Active)
        {
            throw new BusinessRuleException(SalesProblemCodes.CustomerInactive, "The customer is inactive.");
        }

        var allocations = request.Allocations ?? [];
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await EnsureAllocatableAsync(customer.Id, allocations, request.Amount, cancellationToken);
        var number = await _numbers.NextAsync(CustomerReceipt.SeriesCode, CompanyId, receivedOn, _clock.UtcNow, cancellationToken);
        var receipt = new CustomerReceipt
        {
            Number = number,
            CustomerId = customer.Id,
            ReceivedOn = receivedOn,
            Amount = request.Amount,
            Mode = request.Mode,
            Reference = request.Reference.TrimToNull(),
            Note = request.Note.TrimToNull(),
            AllocatedAmount = allocations.Sum(a => a.Amount),
        };
        _db.CustomerReceipts.Add(receipt);
        AddAllocations(receipt.Id, allocations);

        await _db.SaveChangesAsync(cancellationToken);
        var dto = (await _queries.ToDtosAsync([receipt], cancellationToken))[0];
        await _idempotency.CompleteInTransactionAsync(201, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    /// <summary>Settles more invoices of the receipt's customer from what the receipt has not allocated yet (the advance).</summary>
    public async Task<CustomerReceiptDto> AllocateAsync(Guid customerReceiptId, ReceiptAllocationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var head = await _db.CustomerReceipts.AsNoTracking().Where(r => r.Id == customerReceiptId).Select(r => new { r.CustomerId })
            .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // The invoices first, then the receipt: the same order as a new receipt takes them, so the two cannot deadlock.
        await EnsureAllocatableAsync(head.CustomerId, request.Allocations, null, cancellationToken);
        // The receipt row lock must stay before the UnallocatedAmount read below.
        await ReceivableLocks.ReceiptAsync(_db, CompanyId, customerReceiptId, cancellationToken);
        var receipt = await _db.CustomerReceipts.FirstAsync(r => r.Id == customerReceiptId, cancellationToken);
        var added = request.Allocations.Sum(a => a.Amount);
        if (added > receipt.UnallocatedAmount)
        {
            throw ExceedsReceipt(receipt.UnallocatedAmount, added);
        }

        receipt.AllocatedAmount += added;
        AddAllocations(receipt.Id, request.Allocations);

        await _db.SaveChangesAsync(cancellationToken);
        var dto = (await _queries.ToDtosAsync([receipt], cancellationToken))[0];
        await _idempotency.CompleteInTransactionAsync(200, dto, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dto;
    }

    private static BusinessRuleException ExceedsReceipt(decimal available, decimal requested) =>
        new(SalesProblemCodes.AllocationExceedsReceipt, "The allocations are more than the unallocated amount of the receipt.")
        {
            Extensions = new Dictionary<string, object> { ["unallocated"] = available, ["requested"] = requested },
        };

    private void AddAllocations(Guid customerReceiptId, IReadOnlyList<ReceiptAllocationWriteRequest> allocations)
    {
        var now = _clock.UtcNow;
        foreach (var allocation in allocations)
        {
            _db.ReceiptAllocations.Add(new ReceiptAllocation
            {
                CustomerReceiptId = customerReceiptId,
                SalesInvoiceId = allocation.SalesInvoiceId,
                Amount = allocation.Amount,
                AllocatedAt = now,
            });
        }
    }

    /// <summary>
    /// Locks the invoices (404 for one of another company), refuses another customer's invoice, a cancelled one and an allocation above
    /// what its invoice owes, and, for a new receipt, the sum above its amount. Under the locks, so the outstanding it reads is final
    /// for this transaction.
    /// </summary>
    private async Task EnsureAllocatableAsync(
        Guid? customerId, IReadOnlyList<ReceiptAllocationWriteRequest> allocations, decimal? receiptAmount, CancellationToken cancellationToken)
    {
        if (allocations.Count == 0)
        {
            return;
        }

        var invoiceIds = allocations.Select(a => a.SalesInvoiceId).Distinct().Order().ToList();
        await ReceivableLocks.InvoicesAsync(_db, CompanyId, invoiceIds, cancellationToken);
        var invoices = await _db.SalesInvoices.AsNoTracking().Where(i => invoiceIds.Contains(i.Id))
            .Select(i => new { i.Id, i.CustomerId, i.Status, i.GrandTotal }).ToDictionaryAsync(i => i.Id, cancellationToken);
        if (invoices.Values.Any(i => customerId is null || i.CustomerId != customerId))
        {
            throw new BusinessRuleException(SalesProblemCodes.AllocationCustomerMismatch, "An invoice belongs to another customer.");
        }

        if (invoices.Values.Any(i => i.Status != SalesInvoiceStatus.Issued))
        {
            throw new BusinessRuleException(SalesProblemCodes.InvoiceCancelled, "A cancelled invoice cannot be paid.");
        }

        var allocated = await ReceivableBalances.AllocatedAsync(_db, invoiceIds, cancellationToken);
        var credited = await ReceivableBalances.CreditedAsync(_db, invoiceIds, cancellationToken);
        foreach (var allocation in allocations)
        {
            var invoice = invoices[allocation.SalesInvoiceId];
            var outstanding = CustomerBalance.InvoiceOutstanding(invoice.GrandTotal, allocated.GetValueOrDefault(invoice.Id), credited.GetValueOrDefault(invoice.Id));
            if (allocation.Amount > outstanding)
            {
                throw new BusinessRuleException(SalesProblemCodes.AllocationExceedsOutstanding, "More than the invoice still owes.")
                {
                    Extensions = new Dictionary<string, object>
                    {
                        ["salesInvoiceId"] = invoice.Id,
                        ["outstanding"] = outstanding,
                        ["requested"] = allocation.Amount,
                    },
                };
            }
        }

        if (receiptAmount is { } amount && allocations.Sum(a => a.Amount) > amount)
        {
            throw ExceedsReceipt(amount, allocations.Sum(a => a.Amount));
        }
    }
}
