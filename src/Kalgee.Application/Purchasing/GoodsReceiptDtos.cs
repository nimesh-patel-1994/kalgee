using FluentValidation;

using Kalgee.Application.Files;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Purchasing;

/// <summary>Contract schema <c>PurchaseHoldingInput</c>: the new lot or batch of a received line.</summary>
public sealed record PurchaseHoldingInput
{
    public string? Number { get; init; }

    public DateOnly? ManufacturedOn { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public decimal? SellingPrice { get; init; }

    public decimal? Mrp { get; init; }
}

public sealed record GoodsReceiptLineRequest
{
    public required Guid PurchaseOrderLineId { get; init; }

    public required decimal Quantity { get; init; }

    public PurchaseHoldingInput? Holding { get; init; }
}

/// <summary>Contract schema <c>GoodsReceiptCreate</c>.</summary>
public sealed record GoodsReceiptRequest
{
    public required Guid PurchaseOrderId { get; init; }

    public DateOnly? ReceivedOn { get; init; }

    public string? ChallanNumber { get; init; }

    public string? Notes { get; init; }

    public IReadOnlyList<Guid>? PhotoFileIds { get; init; }

    public required IReadOnlyList<GoodsReceiptLineRequest> Lines { get; init; }
}

/// <summary>Contract schema <c>FileIdList</c>.</summary>
public sealed record FileIdListRequest
{
    public required IReadOnlyList<Guid> FileIds { get; init; }
}

public sealed record GoodsReceiptQuery(int? Page, int? PageSize, Guid? PurchaseOrderId, Guid? SupplierId);

public sealed record GoodsReceiptLineDto(
    Guid Id,
    Guid PurchaseOrderLineId,
    Guid StockItemId,
    string ItemName,
    string UnitCode,
    decimal Quantity,
    decimal UnitCost,
    Guid HoldingId,
    string HoldingNumber,
    decimal BilledQty)
{
    public HoldingKind HoldingKind { get; init; }

    public DateOnly? ExpiryDate { get; init; }
}

public record GoodsReceiptSummaryDto(
    Guid Id,
    string Number,
    Guid PurchaseOrderId,
    string PurchaseOrderNumber,
    string SupplierName,
    DateOnly ReceivedOn)
{
    public bool FullyBilled { get; init; }
}

public sealed record GoodsReceiptDto(
    Guid Id,
    string Number,
    Guid PurchaseOrderId,
    string PurchaseOrderNumber,
    string SupplierName,
    DateOnly ReceivedOn,
    IReadOnlyList<GoodsReceiptLineDto> Lines,
    IReadOnlyList<FileRefDto> Photos)
    : GoodsReceiptSummaryDto(Id, Number, PurchaseOrderId, PurchaseOrderNumber, SupplierName, ReceivedOn)
{
    public string? ChallanNumber { get; init; }

    public string? Notes { get; init; }

    public string? ReceivedByName { get; init; }
}

public sealed class PurchaseHoldingInputValidator : AbstractValidator<PurchaseHoldingInput>
{
    public PurchaseHoldingInputValidator()
    {
        RuleFor(h => h.Number).Must(n => StockRules.IsValidHoldingNumber(n!)).WithMessage("Use 1 to 30 letters, digits, dots, dashes, underscores or slashes.")
            .When(h => !string.IsNullOrWhiteSpace(h.Number));
        RuleFor(h => h.ExpiryDate).Must((h, expiry) => expiry >= h.ManufacturedOn).WithMessage("The expiry date cannot be before the manufacturing date.")
            .When(h => h.ExpiryDate is not null && h.ManufacturedOn is not null);
        RuleFor(h => h.SellingPrice).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(h => h.SellingPrice is not null);
        RuleFor(h => h.Mrp).Must(p => StockValidation.IsMoney(p!.Value)).WithMessage(StockValidation.MoneyMessage).When(h => h.Mrp is not null);
    }
}

public sealed class GoodsReceiptRequestValidator : AbstractValidator<GoodsReceiptRequest>
{
    public GoodsReceiptRequestValidator()
    {
        RuleFor(r => r.PurchaseOrderId).NotEmpty();
        RuleFor(r => r.ChallanNumber).MaximumLength(GoodsReceipt.MaxChallanLength);
        RuleFor(r => r.Notes).MaximumLength(GoodsReceipt.MaxNotesLength);
        RuleFor(r => r.PhotoFileIds).Must(ids => ids!.Count <= GoodsReceipt.MaxPhotos).WithMessage("Add at most 10 photos.")
            .When(r => r.PhotoFileIds is not null);
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= GoodsReceipt.MaxLines }).WithMessage("Enter 1 to 50 lines.");
        RuleForEach(r => r.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(l => l.PurchaseOrderLineId).NotEmpty();
            line.RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
            line.RuleFor(l => l.Holding!).SetValidator(new PurchaseHoldingInputValidator()).When(l => l.Holding is not null);
        });
    }
}

public sealed class FileIdListRequestValidator : AbstractValidator<FileIdListRequest>
{
    public FileIdListRequestValidator()
    {
        RuleFor(r => r.FileIds).Must(ids => ids is { Count: >= 1 and <= GoodsReceipt.MaxPhotos }).WithMessage("Give 1 to 10 files.");
    }
}
