using FluentValidation;

using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Purchasing;

public static class PurchasingProblemCodes
{
    public const string DuplicateItem = "duplicate-item";
    public const string SupplierInactive = "supplier-inactive";
    public const string SupplierRequired = "supplier-required";
    public const string PoNotEditable = "po-not-editable";
    public const string PoNotCancellable = "po-not-cancellable";
    public const string AlertNotOpen = "alert-not-open";
    public const string PoNotReceivable = "po-not-receivable";
    public const string ReceiptExceedsOpenQuantity = "receipt-exceeds-open-quantity";
    public const string TooManyPhotos = "too-many-photos";
    public const string BillNumberTaken = "bill-number-taken";
    public const string GrnSupplierMismatch = "grn-supplier-mismatch";
    public const string BillExceedsReceived = "bill-exceeds-received";
    public const string ReturnExceedsBilled = "return-exceeds-billed";
    public const string AllocationExceedsOutstanding = "allocation-exceeds-outstanding";
    public const string AllocationExceedsPayment = "allocation-exceeds-payment";
    public const string AllocationSupplierMismatch = "allocation-supplier-mismatch";
}

public sealed record PurchaseOrderLineRequest
{
    public required Guid StockItemId { get; init; }

    public required decimal Quantity { get; init; }

    public required decimal Rate { get; init; }

    public required decimal IgstRate { get; init; }
}

/// <summary>Contract schema <c>PurchaseOrderWrite</c>.</summary>
public record PurchaseOrderRequest
{
    public required Guid SupplierId { get; init; }

    public DateOnly? OrderDate { get; init; }

    public DateOnly? ExpectedDate { get; init; }

    public string? Notes { get; init; }

    public required IReadOnlyList<PurchaseOrderLineRequest> Lines { get; init; }
}

public sealed record PurchaseOrderUpdateRequest : PurchaseOrderRequest
{
    public required long Version { get; init; }
}

public sealed record PurchaseOrderFromAlertRequest
{
    public Guid? SupplierId { get; init; }
}

public sealed record PurchaseOrderQuery(int? Page, int? PageSize, string? Q, string? Status, string? Approval, Guid? SupplierId, string? Sort);

public sealed record LineTaxDto(decimal IgstRate, decimal CgstRate, decimal SgstRate, decimal CgstAmount, decimal SgstAmount, decimal IgstAmount);

public sealed record PurchaseOrderLineDto(
    Guid Id,
    Guid StockItemId,
    StockItemType ItemType,
    string ItemName,
    string UnitCode,
    decimal Quantity,
    decimal Rate,
    decimal Taxable,
    LineTaxDto Tax,
    decimal ReceivedQty,
    decimal BilledQty,
    decimal OpenQty)
{
    public string? ItemCode { get; init; }

    public string? Barcode { get; init; }

    public HoldingKind HoldingKind { get; init; }

    public int UnitDecimals { get; init; }
}

public record PurchaseOrderSummaryDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    DateOnly OrderDate,
    PurchaseOrderStatus Status,
    PurchaseOrderApproval Approval,
    decimal GrandTotal,
    long Version)
{
    public DateOnly? ExpectedDate { get; init; }
}

public sealed record PurchaseOrderDto(
    Guid Id,
    string Number,
    Guid SupplierId,
    string SupplierName,
    DateOnly OrderDate,
    PurchaseOrderStatus Status,
    PurchaseOrderApproval Approval,
    decimal GrandTotal,
    long Version,
    SupplyType SupplyType,
    decimal Subtotal,
    decimal TaxTotal,
    IReadOnlyList<PurchaseOrderLineDto> Lines)
    : PurchaseOrderSummaryDto(Id, Number, SupplierId, SupplierName, OrderDate, Status, Approval, GrandTotal, Version)
{
    public string? Notes { get; init; }

    public string? RejectionNote { get; init; }

    public string? RequestedByName { get; init; }

    public Guid? SourceAlertId { get; init; }
}

public sealed class PurchaseOrderLineRequestValidator : AbstractValidator<PurchaseOrderLineRequest>
{
    internal const decimal MaxRate = 99_999_999.9999m;

    public PurchaseOrderLineRequestValidator()
    {
        RuleFor(l => l.StockItemId).NotEmpty();
        RuleFor(l => l.Quantity).GreaterThan(0);
        RuleFor(l => l.Rate).Must(r => r is >= 0 and <= MaxRate && StockRules.HasAtMost(r, 4))
            .WithMessage("Enter a rate from 0 to 99,999,999.9999 with at most 4 decimals.");
        RuleFor(l => l.IgstRate).InclusiveBetween(0, 100);
    }
}

public sealed class PurchaseOrderRequestValidator : AbstractValidator<PurchaseOrderRequest>
{
    public PurchaseOrderRequestValidator()
    {
        RuleFor(r => r.SupplierId).NotEmpty();
        RuleFor(r => r.Notes).MaximumLength(PurchaseOrder.MaxNotesLength);
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= PurchaseOrder.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleForEach(r => r.Lines).NotNull().SetValidator(new PurchaseOrderLineRequestValidator());
    }
}

public sealed class PurchaseOrderUpdateRequestValidator : AbstractValidator<PurchaseOrderUpdateRequest>
{
    public PurchaseOrderUpdateRequestValidator()
    {
        Include(new PurchaseOrderRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
