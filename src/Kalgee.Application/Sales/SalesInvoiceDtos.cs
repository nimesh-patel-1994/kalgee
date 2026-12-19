using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Companies;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Sales;

// Shapes of the sales invoice operations in docs/api-contract.yaml.

public static class SalesProblemCodes
{
    public const string PriceAboveMrp = "price-above-mrp";
    public const string CustomerRequired = "customer-required";
    public const string CustomerInactive = "customer-inactive";
    public const string B2bNeedsGstin = "b2b-needs-gstin";
    public const string ProductNotSellable = "product-not-sellable";
    public const string InvoiceDateBeforeLast = "invoice-date-before-last";
    public const string InvoiceNotCancellable = "invoice-not-cancellable";
    public const string PaymentNotAllowed = "payment-not-allowed";
    public const string AllocationExceedsOutstanding = "allocation-exceeds-outstanding";
    public const string AllocationExceedsReceipt = "allocation-exceeds-receipt";
    public const string AllocationCustomerMismatch = "allocation-customer-mismatch";
    public const string InvoiceCancelled = "invoice-cancelled";
    public const string ReturnExceedsSold = "return-exceeds-sold";
    public const string ChallanQuantityExceeded = "challan-quantity-exceeded";
    public const string ChallanClosed = "challan-closed";
    public const string HsnSixDigitsRequired = "hsn-six-digits-required";
}

public sealed record SalesLineRequest
{
    public Guid? ProductId { get; init; }

    public Guid? BatchId { get; init; }

    /// <summary>The challan line to invoice, in an invoice from a challan (the product and batch are then the challan's).</summary>
    public Guid? DeliveryChallanLineId { get; init; }

    public required decimal Quantity { get; init; }

    public decimal? Rate { get; init; }

    public decimal? Discount { get; init; }
}

public sealed record SalesChargeRequest
{
    public required string Label { get; init; }

    public required decimal Amount { get; init; }

    public required decimal IgstRate { get; init; }
}

public sealed record WalkInRequest
{
    public string? Name { get; init; }

    public string? Mobile { get; init; }
}

public sealed record ShipToRequest
{
    public required string Address { get; init; }

    public required string StateCode { get; init; }
}

/// <summary>Contract schema <c>TransportDetails</c>.</summary>
public sealed record TransportDetailsDto
{
    public string? TransporterName { get; init; }

    public string? TransporterId { get; init; }

    public string? VehicleNumber { get; init; }

    public string? EwayBillNumber { get; init; }
}

public sealed record SalesPaymentRequest
{
    public PaymentMode? Mode { get; init; }

    public string? Reference { get; init; }
}

/// <summary>Contract schema <c>SalesInvoiceCreate</c>, also the body of the preview.</summary>
public sealed record SalesInvoiceRequest
{
    public required BillType BillType { get; init; }

    public DateOnly? InvoiceDate { get; init; }

    public Guid? CustomerId { get; init; }

    public WalkInRequest? WalkIn { get; init; }

    public string? BuyerGstin { get; init; }

    public ShipToRequest? ShipTo { get; init; }

    public string? PlaceOfSupplyStateCode { get; init; }

    public InvoiceType? InvoiceType { get; init; }

    /// <summary>Invoices the sold units of this challan; every line then names its challan line.</summary>
    public Guid? DeliveryChallanId { get; init; }

    public required IReadOnlyList<SalesLineRequest> Lines { get; init; }

    public IReadOnlyList<SalesChargeRequest>? Charges { get; init; }

    public TransportDetailsDto? Transport { get; init; }

    public string? Notes { get; init; }

    public DateTimeOffset? DeviceCreatedAt { get; init; }

    public SalesPaymentRequest? Payment { get; init; }
}

public sealed record CancelSalesInvoiceRequest
{
    public required string Reason { get; init; }

    public required long Version { get; init; }
}

public sealed record SalesInvoiceQuery(
    int? Page, int? PageSize, string? Q, Guid? CustomerId, string? BillType, string? InvoiceType, string? Status,
    DateOnly? FromDate, DateOnly? ToDate, string? Sort);

public sealed record SalesPartyDto(string Name)
{
    public string? Gstin { get; init; }

    public string? Mobile { get; init; }

    public string? Email { get; init; }

    public string? Address { get; init; }

    public string? StateCode { get; init; }

    public string? StateName { get; init; }
}

public record SalesInvoiceSummaryDto(
    Guid Id,
    string Number,
    DateOnly InvoiceDate,
    BillType BillType,
    InvoiceType InvoiceType,
    SalesInvoiceStatus Status,
    string BuyerName,
    decimal GrandTotal,
    long Version)
{
    public Guid? CustomerId { get; init; }

    public decimal? Outstanding { get; init; }

    public DateOnly DueDate { get; init; }

    public SalesSource Source { get; init; }
}

public sealed record SalesInvoiceLineDto(
    Guid Id,
    int RequestLineIndex,
    Guid ProductId,
    string ItemName,
    string HsnCode,
    string UnitCode,
    Guid BatchId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal Mrp,
    decimal Quantity,
    decimal Rate,
    decimal Discount,
    TaxType TaxType,
    decimal Taxable,
    LineTaxDto Tax,
    decimal LineTotal,
    decimal ReturnedQty)
{
    public Guid? DeliveryChallanLineId { get; init; }
}

public sealed record SalesInvoiceChargeDto(string Label, decimal Amount, LineTaxDto Tax);

/// <summary>Reserved for the Release 2 e-invoice module.</summary>
public sealed record EInvoiceDto(string? Irn, string? AckNumber, DateTimeOffset? AckDate);

public sealed record SalesReceiptRefDto(Guid CustomerReceiptId, string Number, decimal Amount, PaymentMode Mode, DateOnly ReceivedOn);

public sealed record SalesCreditNoteRefDto(Guid CreditNoteId, string Number, decimal GrandTotal);

public sealed record SalesInvoiceDto(
    Guid Id,
    string Number,
    DateOnly InvoiceDate,
    BillType BillType,
    InvoiceType InvoiceType,
    SalesInvoiceStatus Status,
    string BuyerName,
    decimal GrandTotal,
    long Version,
    SalesPartyDto Seller,
    SalesPartyDto Buyer,
    string PlaceOfSupplyStateCode,
    SupplyType SupplyType,
    bool PricesIncludeTax,
    IReadOnlyList<SalesInvoiceLineDto> Lines,
    IReadOnlyList<SalesInvoiceChargeDto> Charges,
    decimal TaxableTotal,
    decimal CgstTotal,
    decimal SgstTotal,
    decimal IgstTotal,
    decimal ChargesTotal,
    decimal RoundOff,
    DateTimeOffset CreatedAt)
    : SalesInvoiceSummaryDto(Id, Number, InvoiceDate, BillType, InvoiceType, Status, BuyerName, GrandTotal, Version)
{
    public SalesPartyDto? ShipTo { get; init; }

    public string? PlaceOfSupplyStateName { get; init; }

    public string? AmountInWords { get; init; }

    public string? Notes { get; init; }

    public TransportDetailsDto Transport { get; init; } = new();

    public EInvoiceDto EInvoice { get; init; } = new(null, null, null);

    public Guid? DeliveryChallanId { get; init; }

    public DateTimeOffset? DeviceCreatedAt { get; init; }

    public string? ProvisionalNumber { get; init; }

    public DateTimeOffset? CancelledAt { get; init; }

    public string? CancelReason { get; init; }

    public decimal? PaidAmount { get; init; }

    public decimal? CreditNoteTotal { get; init; }

    public IReadOnlyList<SalesReceiptRefDto> Receipts { get; init; } = [];

    public IReadOnlyList<SalesCreditNoteRefDto> CreditNotes { get; init; } = [];
}

public enum SalesPreviewProblemCode
{
    [JsonStringEnumMemberName("insufficient-stock")]
    InsufficientStock,

    [JsonStringEnumMemberName("batch-expired")]
    BatchExpired,

    [JsonStringEnumMemberName("price-above-mrp")]
    PriceAboveMrp,
}

public sealed record SalesPreviewLineDto(
    int RequestLineIndex,
    Guid BatchId,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal Mrp,
    decimal Quantity,
    decimal Rate,
    decimal Discount,
    decimal Taxable,
    LineTaxDto Tax,
    decimal LineTotal);

public sealed record SalesPreviewProblemDto(int RequestLineIndex, SalesPreviewProblemCode Code, string Message)
{
    public decimal? Available { get; init; }

    public decimal? Mrp { get; init; }
}

public sealed record SalesInvoicePreviewDto(
    InvoiceType SuggestedInvoiceType,
    InvoiceType InvoiceType,
    string PlaceOfSupplyStateCode,
    PlaceOfSupplySource PlaceOfSupplySource,
    SupplyType SupplyType,
    IReadOnlyList<decimal> GstRates,
    IReadOnlyList<SalesPreviewLineDto> Lines,
    IReadOnlyList<SalesPreviewProblemDto> Problems,
    decimal TaxableTotal,
    decimal CgstTotal,
    decimal SgstTotal,
    decimal IgstTotal,
    decimal ChargesTotal,
    decimal RoundOff,
    decimal GrandTotal);

public sealed class SalesLineRequestValidator : AbstractValidator<SalesLineRequest>
{
    public SalesLineRequestValidator()
    {
        RuleFor(l => l.ProductId).NotEmpty().WithMessage("Choose a product.").When(l => l.DeliveryChallanLineId is null);
        RuleFor(l => l.BatchId).Null().WithMessage("The batch of a challan line is the challan's.").When(l => l.DeliveryChallanLineId is not null);
        RuleFor(l => l.Quantity).Must(q => StockRules.IsValidQuantity(q, 3)).WithMessage(StockValidation.QuantityMessage);
        RuleFor(l => l.Rate).Must(r => r is >= 0 and <= PurchaseOrderLineRequestValidator.MaxRate && StockRules.HasAtMost(r.Value, 4))
            .WithMessage("Enter a rate from 0 to 99,999,999.9999 with at most 4 decimals.").When(l => l.Rate is not null);
        RuleFor(l => l.Discount).Must(d => StockValidation.IsMoney(d!.Value)).WithMessage(StockValidation.MoneyMessage).When(l => l.Discount is not null);
    }
}

public sealed class SalesInvoiceRequestValidator : AbstractValidator<SalesInvoiceRequest>
{
    private const int MaxTransporterNameLength = 100;
    private const int MaxTransportNumberLength = 15;
    private const int MaxEwayBillLength = 12;

    public SalesInvoiceRequestValidator()
    {
        RuleFor(r => r.BillType).IsInEnum();
        RuleFor(r => r.InvoiceType).IsInEnum();
        RuleFor(r => r.Lines).Must(l => l is { Count: >= 1 and <= SalesInvoiceRules.MaxLines }).WithMessage("Enter 1 to 100 lines.");
        RuleFor(r => r.Lines).Must(lines => lines.All(l => l?.DeliveryChallanLineId is not null))
            .WithMessage("Every line of an invoice from a challan names its challan line.")
            .When(r => r.DeliveryChallanId is not null && r.Lines is not null);
        RuleFor(r => r.Lines).Must(lines => lines.All(l => l?.DeliveryChallanLineId is null))
            .WithMessage("Name the delivery challan to invoice its lines.")
            .When(r => r.DeliveryChallanId is null && r.Lines is not null);
        RuleFor(r => r.Lines)
            .Must(lines => lines.Where(l => l?.DeliveryChallanLineId is not null).GroupBy(l => l.DeliveryChallanLineId).All(g => g.Count() == 1))
            .WithMessage("Each challan line can be invoiced on one line only.")
            .When(r => r.Lines is not null);
        RuleForEach(r => r.Lines).NotNull().SetValidator(new SalesLineRequestValidator());
        RuleFor(r => r.Lines)
            .Must(lines => lines.Where(l => l?.BatchId is not null).GroupBy(l => l.BatchId).All(g => g.Count() == 1))
            .WithMessage("Each batch can be chosen on one line only.")
            .When(r => r.Lines is not null);
        RuleFor(r => r.Charges).Must(c => c!.Count <= SalesInvoiceRules.MaxCharges).WithMessage("Enter at most 3 charges.")
            .When(r => r.Charges is not null);
        RuleForEach(r => r.Charges).NotNull().ChildRules(charge =>
        {
            charge.RuleFor(c => c.Label)
                .Must(l => !string.IsNullOrWhiteSpace(l) && l.Trim().Length <= SalesInvoiceRules.MaxChargeLabelLength)
                .WithMessage("Enter a label of 1 to 40 characters.");
            charge.RuleFor(c => c.Amount).Must(a => a is > 0 and <= 99_999_999.99m && StockRules.HasAtMost(a, 2))
                .WithMessage("Enter an amount above 0 with at most 2 decimals.");
            charge.RuleFor(c => c.IgstRate).InclusiveBetween(0, 100);
        });
        RuleFor(r => r.WalkIn).Null().WithMessage("Give a customer or a walk-in buyer, not both.").When(r => r.CustomerId is not null);
        RuleFor(r => r.WalkIn!.Name).MaximumLength(Customer.MaxNameLength).When(r => r.WalkIn is not null);
        RuleFor(r => r.WalkIn!.Mobile).Matches(CustomerWriteRequestValidator.MobilePattern).WithMessage(CustomerWriteRequestValidator.MobileMessage)
            .When(r => !string.IsNullOrWhiteSpace(r.WalkIn?.Mobile));
        RuleFor(r => r.BuyerGstin).ValidGstin().When(r => !string.IsNullOrWhiteSpace(r.BuyerGstin));
        RuleFor(r => r.BuyerGstin).Null().WithMessage("A GSTIN is given with a customer only.").When(r => r.CustomerId is null);
        RuleFor(r => r.ShipTo!.Address)
            .Must(a => !string.IsNullOrWhiteSpace(a) && a.Length <= SalesInvoiceRules.MaxAddressLength)
            .WithMessage("Enter a shipping address of at most 400 characters.")
            .When(r => r.ShipTo is not null);
        RuleFor(r => r.ShipTo!.StateCode).Must(s => s is not null && GstStates.Exists(s)).WithMessage("Choose a state.").When(r => r.ShipTo is not null);
        RuleFor(r => r.PlaceOfSupplyStateCode).Must(s => GstStates.Exists(s!)).WithMessage("Choose a state.")
            .When(r => r.PlaceOfSupplyStateCode is not null);
        RuleFor(r => r.Transport!.TransporterName).MaximumLength(MaxTransporterNameLength).When(r => r.Transport is not null);
        RuleFor(r => r.Transport!.TransporterId).MaximumLength(MaxTransportNumberLength).When(r => r.Transport is not null);
        RuleFor(r => r.Transport!.VehicleNumber).MaximumLength(MaxTransportNumberLength).When(r => r.Transport is not null);
        RuleFor(r => r.Transport!.EwayBillNumber).MaximumLength(MaxEwayBillLength).When(r => r.Transport is not null);
        RuleFor(r => r.Notes).MaximumLength(SalesInvoiceRules.MaxNotesLength);
        RuleFor(r => r.Payment!.Mode).IsInEnum().When(r => r.Payment is not null);
        RuleFor(r => r.Payment!.Reference).MaximumLength(SupplierPayment.MaxReferenceLength).When(r => r.Payment is not null);
    }
}

public sealed class CancelSalesInvoiceRequestValidator : AbstractValidator<CancelSalesInvoiceRequest>
{
    public CancelSalesInvoiceRequestValidator()
    {
        RuleFor(r => r.Reason)
            .Must(n => n is not null && n.Trim().Length is >= SalesInvoiceRules.MinCancelReasonLength and <= SalesInvoiceRules.MaxCancelReasonLength)
            .WithMessage("Enter a reason of 3 to 500 characters.");
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
