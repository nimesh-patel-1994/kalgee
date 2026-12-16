using FluentValidation;

using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Purchasing;

/// <summary>Contract schema <c>DebitNoteCreate</c> (its line is the anonymous item object).</summary>
public sealed record DebitNoteLineRequest
{
    public required Guid PurchaseBillLineId { get; init; }

    public required decimal Quantity { get; init; }
}

public sealed record DebitNoteRequest
{
    public required Guid PurchaseBillId { get; init; }

    public DateOnly? NoteDate { get; init; }

    public required string Reason { get; init; }

    public required IReadOnlyList<DebitNoteLineRequest> Lines { get; init; }
}

public sealed record DebitNoteQuery(int? Page, int? PageSize, Guid? SupplierId, Guid? PurchaseBillId);

public sealed record DebitNoteLineDto(Guid PurchaseBillLineId, string ItemName, string HoldingNumber, decimal Quantity, decimal NetRate, decimal Taxable, LineTaxDto Tax);

public sealed record DebitNoteDto(
    Guid Id,
    string Number,
    Guid PurchaseBillId,
    string PurchaseBillNumber,
    Guid SupplierId,
    string SupplierName,
    DateOnly NoteDate,
    string Reason,
    decimal TaxableTotal,
    decimal CgstTotal,
    decimal SgstTotal,
    decimal IgstTotal,
    decimal GrandTotal,
    IReadOnlyList<DebitNoteLineDto> Lines);

public sealed class DebitNoteLineRequestValidator : AbstractValidator<DebitNoteLineRequest>
{
    public DebitNoteLineRequestValidator()
    {
        RuleFor(l => l.PurchaseBillLineId).NotEmpty();
        RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
    }
}

public sealed class DebitNoteRequestValidator : AbstractValidator<DebitNoteRequest>
{
    public DebitNoteRequestValidator()
    {
        RuleFor(r => r.PurchaseBillId).NotEmpty();
        RuleFor(r => r.Reason).Must(r => r is not null && r.Trim().Length is >= DebitNote.MinReasonLength and <= DebitNote.MaxReasonLength)
            .WithMessage("Enter the reason, 3 to 500 characters.");
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= DebitNote.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().SetValidator(new DebitNoteLineRequestValidator());
        RuleFor(r => r.Lines).Must(l => l.Where(x => x is not null).Select(x => x.PurchaseBillLineId).Distinct().Count() == l.Count(x => x is not null))
            .WithMessage("A bill line can be returned once in a debit note.").When(r => r.Lines is not null);
    }
}
