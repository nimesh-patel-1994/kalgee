using FluentValidation;

using Kalgee.Application.Files;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Purchasing;

/// <summary>Contract schema <c>PurchaseBillLineWrite</c>.</summary>
public sealed record PurchaseBillLineRequest
{
    public Guid? GoodsReceiptLineId { get; init; }

    public Guid? StockItemId { get; init; }

    public PurchaseHoldingInput? Holding { get; init; }

    public required decimal Quantity { get; init; }

    public required decimal Rate { get; init; }

    public decimal? Discount { get; init; }

    public required decimal IgstRate { get; init; }
}

/// <summary>Contract schema <c>PurchaseBillCreate</c>.</summary>
public sealed record PurchaseBillRequest
{
    public required Guid SupplierId { get; init; }

    public required string SupplierBillNumber { get; init; }

    public required DateOnly BillDate { get; init; }

    public Guid? GoodsReceiptId { get; init; }

    public Guid? AttachmentFileId { get; init; }

    public decimal? Freight { get; init; }

    public decimal? FreightIgstRate { get; init; }

    public decimal? OtherCharges { get; init; }

    public decimal? OtherChargesIgstRate { get; init; }

    public decimal? RoundOff { get; init; }

    public required IReadOnlyList<PurchaseBillLineRequest> Lines { get; init; }
}

/// <summary>Contract schema <c>BillAttachment</c>.</summary>
public sealed record BillAttachmentRequest
{
    public required Guid FileId { get; init; }

    public required long Version { get; init; }
}

public sealed record PurchaseBillQuery(int? Page, int? PageSize, string? Q, Guid? SupplierId, string? Status, DateOnly? FromDate, DateOnly? ToDate);

public record PurchaseBillSummaryDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    string SupplierBillNumber,
    DateOnly BillDate,
    DateOnly DueDate,
    decimal GrandTotal,
    decimal Outstanding)
{
    public Guid? GoodsReceiptId { get; init; }
}

public sealed record PurchaseBillLineDto(
    Guid Id,
    Guid StockItemId,
    string ItemName,
    string UnitCode,
    decimal Quantity,
    decimal Rate,
    decimal Discount,
    decimal NetRate,
    decimal Taxable,
    LineTaxDto Tax,
    decimal ReturnedQty)
{
    public string? HsnCode { get; init; }

    public Guid? GoodsReceiptLineId { get; init; }

    public Guid? HoldingId { get; init; }

    public string? HoldingNumber { get; init; }
}

public sealed record PurchaseBillDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    string SupplierBillNumber,
    DateOnly BillDate,
    DateOnly DueDate,
    decimal GrandTotal,
    decimal Outstanding,
    SupplyType SupplyType,
    decimal Subtotal,
    decimal Freight,
    decimal OtherCharges,
    decimal CgstTotal,
    decimal SgstTotal,
    decimal IgstTotal,
    decimal RoundOff,
    IReadOnlyList<PurchaseBillLineDto> Lines,
    decimal PaidAmount,
    decimal DebitNoteTotal,
    long Version)
    : PurchaseBillSummaryDto(Id, Number, SupplierId, SupplierName, SupplierBillNumber, BillDate, DueDate, GrandTotal, Outstanding)
{
    public string? SupplierGstin { get; init; }

    public string SupplierStateCode { get; init; } = string.Empty;

    public string? GoodsReceiptNumber { get; init; }

    public LineTaxDto FreightTax { get; init; } = null!;

    public LineTaxDto OtherChargesTax { get; init; } = null!;

    public FileRefDto? Attachment { get; init; }
}

public sealed record PurchaseBillDraftLineDto(
    Guid GoodsReceiptLineId, string ItemName, string UnitCode, decimal UnbilledQty, decimal PoRate, decimal IgstRate);

public sealed record PurchaseBillDraftDto(Guid GoodsReceiptId, Guid SupplierId, SupplyType SupplyType, IReadOnlyList<PurchaseBillDraftLineDto> Lines);

public sealed class PurchaseBillLineRequestValidator : AbstractValidator<PurchaseBillLineRequest>
{
    public PurchaseBillLineRequestValidator()
    {
        RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        RuleFor(l => l.Rate).Must(r => r is >= 0 and <= PurchaseOrderLineRequestValidator.MaxRate && StockRules.HasAtMost(r, 4))
            .WithMessage("Enter a rate from 0 to 99,999,999.9999 with at most 4 decimals.");
        // Only for a quantity and rate that are in range, so their product cannot overflow.
        RuleFor(l => l.Discount).Must((l, d) => StockValidation.IsMoney(d!.Value) && d <= l.Quantity * l.Rate)
            .WithMessage("The discount is an amount from 0 to quantity x rate, with at most 2 decimals.")
            .When(l => l.Discount is not null && l.Quantity is > 0 and <= 9_999_999.999m && l.Rate is >= 0 and <= PurchaseOrderLineRequestValidator.MaxRate);
        RuleFor(l => l.IgstRate).InclusiveBetween(0, 100);
        RuleFor(l => l.Holding!).SetValidator(new PurchaseHoldingInputValidator()).When(l => l.Holding is not null);
    }
}

public sealed class PurchaseBillRequestValidator : AbstractValidator<PurchaseBillRequest>
{
    public PurchaseBillRequestValidator()
    {
        RuleFor(r => r.SupplierId).NotEmpty();
        RuleFor(r => r.SupplierBillNumber).Must(n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length <= PurchaseBill.MaxSupplierBillNumberLength)
            .WithMessage("Enter the supplier's bill number, 1 to 40 characters.");
        RuleFor(r => r.Freight).Must(a => StockValidation.IsMoney(a!.Value)).WithMessage(StockValidation.MoneyMessage).When(r => r.Freight is not null);
        RuleFor(r => r.OtherCharges).Must(a => StockValidation.IsMoney(a!.Value)).WithMessage(StockValidation.MoneyMessage)
            .When(r => r.OtherCharges is not null);
        RuleFor(r => r.FreightIgstRate).InclusiveBetween(0, 100);
        RuleFor(r => r.OtherChargesIgstRate).InclusiveBetween(0, 100);
        // A charge is taxed at its own rate (0 included), so the rate has to be said (OQ-61).
        RuleFor(r => r.FreightIgstRate).NotNull().WithMessage("Choose the GST rate of the freight.").When(r => r.Freight > 0);
        RuleFor(r => r.OtherChargesIgstRate).NotNull().WithMessage("Choose the GST rate of the other charges.").When(r => r.OtherCharges > 0);
        RuleFor(r => r.RoundOff).Must(a => Math.Abs(a!.Value) <= PurchaseBill.MaxRoundOff && StockRules.HasAtMost(a.Value, 2))
            .WithMessage("The round-off is from -0.99 to 0.99.").When(r => r.RoundOff is not null);
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= PurchaseBill.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().SetValidator(new PurchaseBillLineRequestValidator());
        // A bill of a receipt names its lines; a direct bill names items and their new lots or batches.
        RuleFor(r => r.Lines)
            .Must((r, lines) => lines.All(l => l is null || (r.GoodsReceiptId is null
                ? l.StockItemId is not null && l.GoodsReceiptLineId is null
                : l.GoodsReceiptLineId is not null && l.StockItemId is null && l.Holding is null)))
            .WithMessage("On a goods receipt bill give goodsReceiptLineId only; on a direct bill give stockItemId (and its holding).")
            .When(r => r.Lines is not null);
    }
}

public sealed class BillAttachmentRequestValidator : AbstractValidator<BillAttachmentRequest>
{
    public BillAttachmentRequestValidator()
    {
        RuleFor(r => r.FileId).NotEmpty();
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
