using FluentValidation;

using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Sales;

// Shapes of the credit note operations in docs/api-contract.yaml (WB-2.2.4).

/// <summary>One line of contract schema <c>CreditNoteCreate</c>.</summary>
public sealed record CreditNoteLineRequest
{
    public required Guid SalesInvoiceLineId { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>False for damaged goods, which are not put back in stock.</summary>
    public bool Restock { get; init; } = true;
}

public sealed record CreditNoteRequest
{
    public required Guid SalesInvoiceId { get; init; }

    public DateOnly? NoteDate { get; init; }

    public required string Reason { get; init; }

    public required IReadOnlyList<CreditNoteLineRequest> Lines { get; init; }
}

public sealed record CreditNoteQuery(int? Page, int? PageSize, Guid? CustomerId, Guid? SalesInvoiceId, string? InvoiceType);

public sealed record CreditNoteLineDto(
    Guid SalesInvoiceLineId, string ItemName, string BatchNumber, decimal Quantity, bool Restocked, decimal Taxable, LineTaxDto Tax);

public sealed record CreditNoteDto(
    Guid Id,
    string Number,
    Guid SalesInvoiceId,
    string SalesInvoiceNumber,
    string BuyerName,
    InvoiceType InvoiceType,
    DateOnly NoteDate,
    string Reason,
    SupplyType SupplyType,
    decimal TaxableTotal,
    decimal CgstTotal,
    decimal SgstTotal,
    decimal IgstTotal,
    decimal RoundOff,
    decimal GrandTotal,
    IReadOnlyList<CreditNoteLineDto> Lines)
{
    public Guid? CustomerId { get; init; }
}

public sealed class CreditNoteLineRequestValidator : AbstractValidator<CreditNoteLineRequest>
{
    public CreditNoteLineRequestValidator()
    {
        RuleFor(l => l.SalesInvoiceLineId).NotEmpty();
        RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
    }
}

public sealed class CreditNoteRequestValidator : AbstractValidator<CreditNoteRequest>
{
    public CreditNoteRequestValidator()
    {
        RuleFor(r => r.SalesInvoiceId).NotEmpty();
        RuleFor(r => r.Reason).Must(r => r is not null && r.Trim().Length is >= CreditNote.MinReasonLength and <= CreditNote.MaxReasonLength)
            .WithMessage("Enter the reason, 3 to 500 characters.");
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= CreditNote.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().SetValidator(new CreditNoteLineRequestValidator());
        RuleFor(r => r.Lines).Must(l => l.Where(x => x is not null).Select(x => x.SalesInvoiceLineId).Distinct().Count() == l.Count(x => x is not null))
            .WithMessage("An invoice line can be returned once in a credit note.").When(r => r.Lines is not null);
    }
}
