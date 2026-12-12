using FluentValidation;

using Kalgee.Application.Tax;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Products;

// Shapes of the product operations in docs/api-contract.yaml.

public static class ProductProblemCodes
{
    public const string SkuTaken = "sku-taken";
    public const string BarcodeTaken = "barcode-taken";
    public const string BarcodeNotEncodable = "barcode-not-encodable";
    public const string PriceAboveMrp = "price-above-mrp";
    public const string TaxDefaultsNotSet = "tax-defaults-not-set";
    public const string UnitLocked = "unit-locked";
    public const string ProductInUse = "product-in-use";
    public const string ImageInUse = "image-in-use";
}

/// <summary>Contract schema <c>ProductWrite</c>. Exactly one of <see cref="CategoryId"/> and <see cref="GlobalCategoryId"/>.</summary>
public record ProductWriteRequest
{
    public required string Name { get; init; }

    public required string Sku { get; init; }

    public string? Barcode { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? GlobalCategoryId { get; init; }

    public Guid? BrandId { get; init; }

    public required Guid UnitId { get; init; }

    public string? Description { get; init; }

    public bool VisibleOnWebsite { get; init; } = true;

    public bool Active { get; init; } = true;

    public required decimal Mrp { get; init; }

    public required decimal SellingPrice { get; init; }

    public decimal? CostPrice { get; init; }

    public decimal? WholesalePrice { get; init; }

    public required string HsnCode { get; init; }

    public required TaxType TaxType { get; init; }

    public required bool TaxOnDefault { get; init; }

    public GstRatesDto? Rates { get; init; }

    /// <summary>Field code of the category's profile to text.</summary>
    public IReadOnlyDictionary<string, string>? Compliance { get; init; }
}

/// <summary>Contract schema <c>ProductUpdate</c>.</summary>
public sealed record ProductUpdateRequest : ProductWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>ProductImagesUpdate</c>.</summary>
public sealed record ProductImagesUpdateRequest
{
    public required IReadOnlyList<Guid> FileIds { get; init; }

    public required long Version { get; init; }
}

/// <summary>Contract schema <c>ProductImage</c>.</summary>
public sealed record ProductImageDto(Guid FileId, int SortOrder, string ContentType);

/// <summary>Contract schema <c>Product</c>: the write fields as saved, and what is derived from other records.</summary>
public sealed record ProductDto(
    Guid Id,
    string Name,
    string Sku,
    Guid UnitId,
    decimal Mrp,
    decimal SellingPrice,
    string HsnCode,
    TaxType TaxType,
    bool TaxOnDefault,
    string CategoryName,
    ComplianceProfileCode ProfileCode,
    string UnitCode,
    int UnitDecimals,
    GstRatesDto Rates,
    IReadOnlyList<ProductImageDto> Images,
    Guid StockItemId,
    decimal OnHandQty,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long Version)
{
    public string? Barcode { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? GlobalCategoryId { get; init; }

    public Guid? BrandId { get; init; }

    public string? Description { get; init; }

    public bool VisibleOnWebsite { get; init; }

    public bool Active { get; init; }

    public decimal? CostPrice { get; init; }

    public decimal? WholesalePrice { get; init; }

    public IReadOnlyDictionary<string, string>? Compliance { get; init; }

    public bool CategoryIsGlobal { get; init; }

    public string? BrandName { get; init; }

    public bool UnitLocked { get; init; }
}

/// <summary>Contract schema <c>ProductSummary</c>; with <c>fields</c> the list returns only the asked properties.</summary>
public sealed record ProductSummaryDto(
    Guid Id,
    string Name,
    string Sku,
    string CategoryName,
    string UnitCode,
    decimal Mrp,
    decimal SellingPrice,
    string HsnCode,
    bool TaxOnDefault,
    GstRatesDto Rates,
    decimal OnHandQty,
    bool Active,
    bool VisibleOnWebsite,
    Guid StockItemId,
    DateTimeOffset UpdatedAt,
    long Version)
{
    public string? Barcode { get; init; }

    public Guid? MainImageFileId { get; init; }
}

/// <summary>Contract schema <c>ProductDefaults</c>: what the product form needs, for anyone who may view products.</summary>
public sealed record ProductDefaultsDto(bool TaxDefaultsConfigured, bool PricesIncludeTax, bool FssaiLicenceConfigured, int MaxImages, int MaxImageBytes)
{
    public GstRatesDto? DefaultRates { get; init; }
}

public sealed record ProductQuery(
    int? Page, int? PageSize, string? Q, string? Fields, Guid? CategoryId, bool? Active, bool? VisibleOnWebsite, string? Sort);

/// <summary>Contract schema <c>ApplyTaxDefaultRequest</c>.</summary>
public sealed record ApplyTaxDefaultRequest
{
    public required IReadOnlyList<Guid> ProductIds { get; init; }
}

/// <summary>Contract schema <c>ApplyTaxDefaultResult</c>.</summary>
public sealed record ApplyTaxDefaultResultDto(int ProductsUpdated);

public sealed class ProductWriteRequestValidator : AbstractValidator<ProductWriteRequest>
{
    public const int MaxComplianceValues = 30;

    public ProductWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Product.MaxNameLength);
        RuleFor(r => r.Sku).Must(ProductRules.IsValidSku).WithMessage("Use 1 to 40 letters, digits, dots, dashes, underscores or slashes.");
        RuleFor(r => r.Barcode)
            .Must(b => Barcode.IsPrintableAscii(b!) && b!.Length <= Product.MaxBarcodeLength).WithMessage("Use up to 48 printable ASCII characters.")
            .Must(b => !Barcode.IsGs1Length(b!) || Barcode.HasValidCheckDigit(b!)).WithMessage("The check digit of this barcode is wrong.")
            .When(r => r.Barcode is not null);
        RuleFor(r => r.CategoryId)
            .Must((r, _) => (r.CategoryId is null) != (r.GlobalCategoryId is null)).WithMessage("Choose exactly one category: own or global.");
        RuleFor(r => r.Description).MaximumLength(Product.MaxDescriptionLength);
        RuleFor(r => r.Mrp).Must(IsMoney).WithMessage(MoneyMessage);
        RuleFor(r => r.SellingPrice).Must(IsMoney).WithMessage(MoneyMessage);
        RuleFor(r => r.CostPrice).Must(p => IsMoney(p!.Value)).WithMessage(MoneyMessage).When(r => r.CostPrice is not null);
        RuleFor(r => r.WholesalePrice).Must(p => IsMoney(p!.Value)).WithMessage(MoneyMessage).When(r => r.WholesalePrice is not null);
        RuleFor(r => r.HsnCode).Must(ProductRules.IsValidHsn).WithMessage("The HSN code has 4 to 8 digits.");
        RuleFor(r => r.TaxType).IsInEnum();
        RuleFor(r => r.Rates).NotNull().WithMessage("Enter the rates, or use the company default.")
            .When(r => r.TaxType == TaxType.Taxable && !r.TaxOnDefault);
        RuleFor(r => r.Rates!.CgstRate).InclusiveBetween(0, 50).Must(v => HasAtMost(v, 3)).WithMessage("CGST has at most 3 decimals.")
            .When(r => r.Rates is not null);
        RuleFor(r => r.Rates!.SgstRate).InclusiveBetween(0, 50).Must(v => HasAtMost(v, 3)).WithMessage("SGST has at most 3 decimals.")
            .When(r => r.Rates is not null);
        RuleFor(r => r.Rates!.IgstRate).InclusiveBetween(0, 100).Must(v => HasAtMost(v, 2)).WithMessage("IGST has at most 2 decimals.")
            .When(r => r.Rates is not null);
        RuleFor(r => r.Compliance).Must(c => c!.Count <= MaxComplianceValues).WithMessage($"Send at most {MaxComplianceValues} compliance values.")
            .Must(c => c!.Values.All(v => v is null || v.Length <= ComplianceRules.MaxLongTextLength)).WithMessage("A compliance value is too long.")
            .When(r => r.Compliance is not null);
    }

    private const string MoneyMessage = "Enter an amount from 0 to 99,999,999.99 with at most 2 decimals.";

    private static bool IsMoney(decimal value) => value is >= 0 and <= Product.MaxPrice && HasAtMost(value, 2);

    private static bool HasAtMost(decimal value, int decimals) => decimal.Round(value, decimals) == value;
}

public sealed class ProductUpdateRequestValidator : AbstractValidator<ProductUpdateRequest>
{
    public ProductUpdateRequestValidator()
    {
        Include(new ProductWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class ProductImagesUpdateRequestValidator : AbstractValidator<ProductImagesUpdateRequest>
{
    public ProductImagesUpdateRequestValidator()
    {
        RuleFor(r => r.FileIds).Must(ids => ids.Count <= ProductImage.MaxImages).WithMessage($"A product has at most {ProductImage.MaxImages} images.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("An image is listed once.");
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class ApplyTaxDefaultRequestValidator : AbstractValidator<ApplyTaxDefaultRequest>
{
    public const int MaxProducts = 500;

    public ApplyTaxDefaultRequestValidator()
    {
        RuleFor(r => r.ProductIds).Must(ids => ids.Count is >= 1 and <= MaxProducts).WithMessage($"Choose 1 to {MaxProducts} products.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("A product is listed once.");
    }
}
