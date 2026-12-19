using FluentValidation;

using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Sales;

// Shapes of the delivery challan operations in docs/api-contract.yaml (WB-2.2.4).

public sealed record ChallanLineRequest
{
    public required Guid ProductId { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>Pin a batch; empty = FEFO (expired batches never).</summary>
    public Guid? BatchId { get; init; }
}

/// <summary>Contract schema <c>DeliveryChallanCreate</c>.</summary>
public sealed record DeliveryChallanRequest
{
    public required ChallanPurpose Purpose { get; init; }

    public DateOnly? ChallanDate { get; init; }

    public Guid? CustomerId { get; init; }

    public string? ConsigneeName { get; init; }

    public string? ConsigneeAddress { get; init; }

    public string? Notes { get; init; }

    public required IReadOnlyList<ChallanLineRequest> Lines { get; init; }
}

public sealed record ChallanReturnLineRequest
{
    public required Guid DeliveryChallanLineId { get; init; }

    public required decimal Quantity { get; init; }
}

public sealed record ChallanReturnRequest
{
    public required IReadOnlyList<ChallanReturnLineRequest> Lines { get; init; }
}

public sealed record DeliveryChallanQuery(int? Page, int? PageSize, string? Q, string? Status, string? Purpose);

public sealed record DeliveryChallanLineDto(
    Guid Id,
    Guid ProductId,
    string ItemName,
    string UnitCode,
    Guid BatchId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal Quantity,
    decimal Rate,
    decimal InvoicedQty,
    decimal ReturnedQty,
    decimal OpenQty);

public sealed record ChallanInvoiceRefDto(Guid SalesInvoiceId, string Number);

public sealed record DeliveryChallanDto(
    Guid Id,
    string Number,
    DateOnly ChallanDate,
    ChallanPurpose Purpose,
    string ConsigneeName,
    ChallanStatus Status,
    decimal ValueTotal,
    IReadOnlyList<DeliveryChallanLineDto> Lines,
    IReadOnlyList<ChallanInvoiceRefDto> Invoices,
    long Version)
{
    public Guid? CustomerId { get; init; }

    public string? ConsigneeAddress { get; init; }

    public string? Notes { get; init; }
}

public sealed class ChallanLineRequestValidator : AbstractValidator<ChallanLineRequest>
{
    public ChallanLineRequestValidator()
    {
        RuleFor(l => l.ProductId).NotEmpty().WithMessage("Choose a product.");
        RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
    }
}

public sealed class DeliveryChallanRequestValidator : AbstractValidator<DeliveryChallanRequest>
{
    public DeliveryChallanRequestValidator()
    {
        RuleFor(r => r.Purpose).IsInEnum();
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= DeliveryChallan.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().SetValidator(new ChallanLineRequestValidator());
        RuleFor(r => r.Lines)
            .Must(lines => lines.Where(l => l?.BatchId is not null).GroupBy(l => l.BatchId).All(g => g.Count() == 1))
            .WithMessage("Each batch can be chosen on one line only.")
            .When(r => r.Lines is not null);
        RuleFor(r => r.ConsigneeName).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Enter who the stock is sent to.")
            .When(r => r.CustomerId is null);
        RuleFor(r => r.ConsigneeName).MaximumLength(DeliveryChallan.MaxConsigneeNameLength);
        RuleFor(r => r.ConsigneeAddress).MaximumLength(DeliveryChallan.MaxConsigneeAddressLength);
        RuleFor(r => r.Notes).MaximumLength(DeliveryChallan.MaxNotesLength);
    }
}

public sealed class ChallanReturnRequestValidator : AbstractValidator<ChallanReturnRequest>
{
    public ChallanReturnRequestValidator()
    {
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= DeliveryChallan.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(l => l.DeliveryChallanLineId).NotEmpty();
            line.RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        });
        RuleFor(r => r.Lines).Must(l => l.Where(x => x is not null).Select(x => x.DeliveryChallanLineId).Distinct().Count() == l.Count(x => x is not null))
            .WithMessage("A challan line can be returned once in a request.").When(r => r.Lines is not null);
    }
}
