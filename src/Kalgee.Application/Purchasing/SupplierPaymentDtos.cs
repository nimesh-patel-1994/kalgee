using FluentValidation;

using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;

namespace Kalgee.Application.Purchasing;

/// <summary>Contract schema <c>AllocationWrite</c>.</summary>
public sealed record AllocationWriteRequest
{
    public required Guid PurchaseBillId { get; init; }

    public required decimal Amount { get; init; }
}

/// <summary>Contract schema <c>SupplierPaymentCreate</c>.</summary>
public sealed record SupplierPaymentRequest
{
    public required Guid SupplierId { get; init; }

    public DateOnly? PaidOn { get; init; }

    public required decimal Amount { get; init; }

    public required PaymentMode Mode { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<AllocationWriteRequest>? Allocations { get; init; }
}

/// <summary>Contract schema <c>AllocationRequest</c>.</summary>
public sealed record AllocationRequest
{
    public required IReadOnlyList<AllocationWriteRequest> Allocations { get; init; }
}

public sealed record SupplierPaymentQuery(int? Page, int? PageSize, Guid? SupplierId, bool? UnallocatedOnly);

public sealed record PaymentAllocationDto(Guid PurchaseBillId, string PurchaseBillNumber, decimal Amount, DateTimeOffset AllocatedAt);

public sealed record SupplierPaymentDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    DateOnly PaidOn,
    decimal Amount,
    PaymentMode Mode,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    IReadOnlyList<PaymentAllocationDto> Allocations)
{
    public string? Reference { get; init; }

    public string? Note { get; init; }
}

public sealed class AllocationWriteRequestValidator : AbstractValidator<AllocationWriteRequest>
{
    public AllocationWriteRequestValidator()
    {
        RuleFor(a => a.PurchaseBillId).NotEmpty();
        RuleFor(a => a.Amount).Must(a => a > 0 && StockValidation.IsMoney(a)).WithMessage("Enter an amount from 0.01 to 99,999,999.99 with at most 2 decimals.");
    }

    /// <summary>One line per bill, so that a request cannot split what it takes from one bill.</summary>
    internal static bool DistinctBills(IReadOnlyList<AllocationWriteRequest> allocations) =>
        allocations.Where(a => a is not null).Select(a => a.PurchaseBillId).Distinct().Count() == allocations.Count(a => a is not null);
}

public sealed class SupplierPaymentRequestValidator : AbstractValidator<SupplierPaymentRequest>
{
    public SupplierPaymentRequestValidator()
    {
        RuleFor(r => r.SupplierId).NotEmpty();
        RuleFor(r => r.Amount).Must(a => a > 0 && StockValidation.IsMoney(a)).WithMessage("Enter an amount from 0.01 to 99,999,999.99 with at most 2 decimals.");
        RuleFor(r => r.Mode).IsInEnum();
        RuleFor(r => r.Reference).MaximumLength(SupplierPayment.MaxReferenceLength);
        RuleFor(r => r.Note).MaximumLength(SupplierPayment.MaxNoteLength);
        RuleFor(r => r.Allocations).Must(a => a!.Count <= SupplierPayment.MaxAllocations).WithMessage("Enter at most 50 allocations.")
            .When(r => r.Allocations is not null);
        RuleForEach(r => r.Allocations).NotNull().SetValidator(new AllocationWriteRequestValidator());
        RuleFor(r => r.Allocations).Must(a => AllocationWriteRequestValidator.DistinctBills(a!)).WithMessage("A bill can be named once.")
            .When(r => r.Allocations is not null);
    }
}

public sealed class AllocationRequestValidator : AbstractValidator<AllocationRequest>
{
    public AllocationRequestValidator()
    {
        RuleFor(r => r.Allocations).Must(a => a is { Count: >= 1 and <= SupplierPayment.MaxAllocations }).WithMessage("Enter 1 to 50 allocations.");
        RuleForEach(r => r.Allocations).NotNull().SetValidator(new AllocationWriteRequestValidator());
        RuleFor(r => r.Allocations).Must(AllocationWriteRequestValidator.DistinctBills).WithMessage("A bill can be named once.")
            .When(r => r.Allocations is not null);
    }
}
