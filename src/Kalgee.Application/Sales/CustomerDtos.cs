using FluentValidation;

using Kalgee.Application.Companies;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Sales;

// Shapes of the customer and sellable product operations in docs/api-contract.yaml.

/// <summary>Contract schema <c>CustomerAddress</c>.</summary>
public sealed record CustomerAddressDto
{
    public string? Line1 { get; init; }

    public string? Line2 { get; init; }

    public string? City { get; init; }

    public string? Pincode { get; init; }

    public string? StateCode { get; init; }
}

/// <summary>Contract schema <c>CustomerWrite</c>. An edit replaces the whole record: what is left out is emptied.</summary>
public record CustomerWriteRequest
{
    public required string Name { get; init; }

    public string? Mobile { get; init; }

    public string? Email { get; init; }

    public string? Gstin { get; init; }

    /// <summary>Needed without a GSTIN; with one it is derived, and a different value is refused.</summary>
    public string? StateCode { get; init; }

    public CustomerAddressDto? BillingAddress { get; init; }

    public CustomerAddressDto? ShippingAddress { get; init; }

    public CustomerType? CustomerType { get; init; }

    public int PaymentTermsDays { get; init; }
}

/// <summary>Contract schema <c>CustomerUpdate</c>.</summary>
public sealed record CustomerUpdateRequest : CustomerWriteRequest
{
    public required bool Active { get; init; }

    public required long Version { get; init; }
}

/// <summary>Contract schema <c>Customer</c>.</summary>
public sealed record CustomerDto(Guid Id, string Name, string StateCode, bool Active, long Version)
{
    public string? Mobile { get; init; }

    public string? Email { get; init; }

    public string? Gstin { get; init; }

    public required CustomerAddressDto BillingAddress { get; init; }

    public CustomerAddressDto? ShippingAddress { get; init; }

    public CustomerType CustomerType { get; init; }

    public int PaymentTermsDays { get; init; }

    /// <summary>What the customer owes (from WB-2.2.3).</summary>
    public decimal? Balance { get; init; }
}

public sealed record CustomerQuery(int? Page, int? PageSize, string? Q, string? CustomerType, bool? Active);

public sealed record SellableProductQuery(int? Page, int? PageSize, string? Q);

public sealed record SellableBatchDto(Guid BatchId, string BatchNumber, DateOnly ExpiryDate, decimal Quantity, decimal SellingPrice, decimal Mrp);

public sealed record SellableProductDto(
    Guid ProductId,
    Guid StockItemId,
    string Name,
    string UnitCode,
    int UnitDecimals,
    string HsnCode,
    decimal IgstRate,
    TaxType TaxType,
    decimal SellingPrice,
    decimal Mrp,
    decimal SellableQty)
{
    public string? Sku { get; init; }

    public string? Barcode { get; init; }

    public decimal? WholesalePrice { get; init; }

    /// <summary>The batch FEFO takes first.</summary>
    public SellableBatchDto? FirstBatch { get; init; }
}

public sealed class CustomerWriteRequestValidator : AbstractValidator<CustomerWriteRequest>
{
    public const string MobilePattern = @"^(\+91)?[6-9][0-9]{9}\z";

    public const string MobileMessage = "Enter a 10-digit mobile number.";

    public CustomerWriteRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(n => n is not null && n.Trim().Length is >= Customer.MinNameLength and <= Customer.MaxNameLength)
            .WithMessage("Enter a name of 2 to 120 characters.");
        RuleFor(r => r.Mobile).Matches(MobilePattern).WithMessage(MobileMessage).When(r => !string.IsNullOrWhiteSpace(r.Mobile));
        RuleFor(r => r.Email).ValidEmail().MaximumLength(Customer.MaxEmailLength).When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.Gstin).ValidGstin().When(r => !string.IsNullOrWhiteSpace(r.Gstin));
        RuleFor(r => r.CustomerType).IsInEnum();
        RuleFor(r => r.PaymentTermsDays).InclusiveBetween(0, Customer.MaxPaymentTermsDays);
        RuleFor(r => r.BillingAddress!).SetValidator(new CustomerAddressValidator()).When(r => r.BillingAddress is not null);
        RuleFor(r => r.ShippingAddress!).SetValidator(new CustomerAddressValidator()).When(r => r.ShippingAddress is not null);
        RuleFor(r => r.ShippingAddress!.StateCode).NotEmpty().WithMessage("Choose the state of the shipping address.")
            .When(r => r.ShippingAddress is { } a
                && !(string.IsNullOrWhiteSpace(a.Line1) && string.IsNullOrWhiteSpace(a.Line2) && string.IsNullOrWhiteSpace(a.City) && string.IsNullOrWhiteSpace(a.Pincode)));
        // The state: the GSTIN's when there is one (another value is wrong), else the one chosen here or on the billing address.
        RuleFor(r => r.StateCode)
            .Must((r, _) => StateCodes(r).Distinct().Count() <= 1)
            .WithMessage("The states of the GSTIN, the customer and the billing address differ.");
        RuleFor(r => r.StateCode)
            .Must((r, _) => StateCodes(r).FirstOrDefault() is { } state && GstStates.Exists(state))
            .WithMessage("Choose the state of the customer.")
            .When(r => string.IsNullOrWhiteSpace(r.Gstin));
    }

    /// <summary>Every state the request names, the GSTIN's first.</summary>
    internal static IEnumerable<string> StateCodes(CustomerWriteRequest request) =>
        new[] { Domain.Tax.Gstin.Parse(request.Gstin, out _)?.StateCode, request.StateCode, request.BillingAddress?.StateCode }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!);
}

public sealed class CustomerUpdateRequestValidator : AbstractValidator<CustomerUpdateRequest>
{
    public CustomerUpdateRequestValidator()
    {
        Include(new CustomerWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class CustomerAddressValidator : AbstractValidator<CustomerAddressDto>
{
    public CustomerAddressValidator()
    {
        RuleFor(a => a.Line1).MaximumLength(Customer.MaxAddressLineLength);
        RuleFor(a => a.Line2).MaximumLength(Customer.MaxAddressLineLength);
        RuleFor(a => a.City).MaximumLength(Customer.MaxCityLength);
        RuleFor(a => a.Pincode).Matches(@"^[1-9][0-9]{5}\z").WithMessage("Enter a 6-digit pincode.")
            .When(a => !string.IsNullOrWhiteSpace(a.Pincode));
        RuleFor(a => a.StateCode).Must(s => GstStates.Exists(s!)).WithMessage("Choose a state.")
            .When(a => !string.IsNullOrWhiteSpace(a.StateCode));
    }
}
