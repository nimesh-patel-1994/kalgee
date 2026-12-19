using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;

namespace Kalgee.Application.Sales;

// Shapes of the receipt, ledger, ageing and turnover operations in docs/api-contract.yaml (TS-032).

/// <summary>Contract schema <c>ReceiptAllocationWrite</c>.</summary>
public sealed record ReceiptAllocationWriteRequest
{
    public required Guid SalesInvoiceId { get; init; }

    public required decimal Amount { get; init; }
}

/// <summary>Contract schema <c>CustomerReceiptCreate</c>.</summary>
public sealed record CustomerReceiptRequest
{
    public required Guid CustomerId { get; init; }

    public DateOnly? ReceivedOn { get; init; }

    public required decimal Amount { get; init; }

    public required PaymentMode Mode { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    public IReadOnlyList<ReceiptAllocationWriteRequest>? Allocations { get; init; }
}

/// <summary>Contract schema <c>ReceiptAllocationRequest</c>.</summary>
public sealed record ReceiptAllocationRequest
{
    public required IReadOnlyList<ReceiptAllocationWriteRequest> Allocations { get; init; }
}

public sealed record CustomerReceiptQuery(int? Page, int? PageSize, Guid? CustomerId, Guid? SalesInvoiceId, bool? UnallocatedOnly);

public sealed record ReceiptAllocationDto(Guid SalesInvoiceId, string SalesInvoiceNumber, decimal Amount, DateTimeOffset AllocatedAt);

/// <summary>Contract <c>CustomerReceipt.status</c>: derived, <c>void</c> for the automatic receipt of a cancelled cash bill.</summary>
public enum CustomerReceiptStatus
{
    [JsonStringEnumMemberName("active")]
    Active,

    [JsonStringEnumMemberName("void")]
    Void,
}

public sealed record CustomerReceiptDto(
    Guid Id,
    string Number,
    CustomerReceiptStatus Status,
    DateOnly ReceivedOn,
    decimal Amount,
    PaymentMode Mode,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    IReadOnlyList<ReceiptAllocationDto> Allocations)
{
    public Guid? CustomerId { get; init; }

    public string? CustomerName { get; init; }

    public Guid? SalesInvoiceId { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }
}

/// <summary>Contract <c>CustomerLedger.items.documentType</c>.</summary>
public enum CustomerLedgerDocumentType
{
    [JsonStringEnumMemberName("invoice")]
    Invoice,

    [JsonStringEnumMemberName("receipt")]
    Receipt,

    [JsonStringEnumMemberName("credit-note")]
    CreditNote,
}

public sealed record CustomerLedgerQuery(int? Page, int? PageSize, DateOnly? FromDate, DateOnly? ToDate);

public sealed record CustomerLedgerEntryDto(
    DateOnly Date, CustomerLedgerDocumentType DocumentType, Guid DocumentId, string Number, decimal Debit, decimal Credit, decimal Balance)
{
    /// <summary>Receipts only.</summary>
    public PaymentMode? Mode { get; init; }

    /// <summary><c>cancelled</c> for a cancelled invoice (and the receipt of a cancelled cash bill), shown with 0.</summary>
    public string? Status { get; init; }
}

/// <summary>Contract schema <c>CustomerLedger</c>: positive balances are receivable from the customer.</summary>
public sealed record CustomerLedgerDto(
    Guid CustomerId,
    string CustomerName,
    decimal OpeningBalance,
    decimal ClosingBalance,
    IReadOnlyList<CustomerLedgerEntryDto> Items,
    int Page,
    int PageSize,
    long TotalCount,
    bool HasNextPage);

/// <summary>Contract schema <c>ReceivableAgeingRow</c>; the totals row has no customer.</summary>
public sealed record ReceivableAgeingRowDto(
    Guid? CustomerId,
    string? CustomerName,
    decimal NotDue,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90,
    decimal UnallocatedCredit,
    decimal Net);

public sealed record ReceivableAgeingDto(
    DateOnly AsOf, ReceivableAgeingRowDto Totals, IReadOnlyList<ReceivableAgeingRowDto> Items, int Page, int PageSize, long TotalCount, bool HasNextPage);

public sealed record TurnoverAmountsDto(decimal B2b, decimal B2c, decimal Total);

public sealed record TurnoverMonthDto(string Month, TurnoverAmountsDto Net);

/// <summary>Contract schema <c>SalesTurnover</c>.</summary>
public sealed record SalesTurnoverDto(
    string FinancialYear, TurnoverAmountsDto Invoices, TurnoverAmountsDto CreditNotes, TurnoverAmountsDto Net, IReadOnlyList<TurnoverMonthDto> Months);

public sealed class ReceiptAllocationWriteRequestValidator : AbstractValidator<ReceiptAllocationWriteRequest>
{
    public ReceiptAllocationWriteRequestValidator()
    {
        RuleFor(a => a.SalesInvoiceId).NotEmpty();
        RuleFor(a => a.Amount).Must(a => a > 0 && StockValidation.IsMoney(a)).WithMessage("Enter an amount from 0.01 to 99,999,999.99 with at most 2 decimals.");
    }

    /// <summary>One line per invoice, so that a request cannot split what it takes from one invoice.</summary>
    internal static bool DistinctInvoices(IReadOnlyList<ReceiptAllocationWriteRequest> allocations) =>
        allocations.Where(a => a is not null).Select(a => a.SalesInvoiceId).Distinct().Count() == allocations.Count(a => a is not null);
}

public sealed class CustomerReceiptRequestValidator : AbstractValidator<CustomerReceiptRequest>
{
    public CustomerReceiptRequestValidator()
    {
        RuleFor(r => r.CustomerId).NotEmpty();
        RuleFor(r => r.Amount).Must(a => a > 0 && StockValidation.IsMoney(a)).WithMessage("Enter an amount from 0.01 to 99,999,999.99 with at most 2 decimals.");
        RuleFor(r => r.Mode).IsInEnum();
        RuleFor(r => r.Reference).MaximumLength(CustomerReceipt.MaxReferenceLength);
        RuleFor(r => r.Note).MaximumLength(CustomerReceipt.MaxNoteLength);
        RuleFor(r => r.Allocations).Must(a => a!.Count <= CustomerReceipt.MaxAllocations).WithMessage("Enter at most 50 allocations.")
            .When(r => r.Allocations is not null);
        RuleForEach(r => r.Allocations).NotNull().SetValidator(new ReceiptAllocationWriteRequestValidator());
        RuleFor(r => r.Allocations).Must(a => ReceiptAllocationWriteRequestValidator.DistinctInvoices(a!)).WithMessage("An invoice can be named once.")
            .When(r => r.Allocations is not null);
    }
}

public sealed class ReceiptAllocationRequestValidator : AbstractValidator<ReceiptAllocationRequest>
{
    public ReceiptAllocationRequestValidator()
    {
        RuleFor(r => r.Allocations).Must(a => a is { Count: >= 1 and <= CustomerReceipt.MaxAllocations }).WithMessage("Enter 1 to 50 allocations.");
        RuleForEach(r => r.Allocations).NotNull().SetValidator(new ReceiptAllocationWriteRequestValidator());
        RuleFor(r => r.Allocations).Must(ReceiptAllocationWriteRequestValidator.DistinctInvoices).WithMessage("An invoice can be named once.")
            .When(r => r.Allocations is not null);
    }
}
