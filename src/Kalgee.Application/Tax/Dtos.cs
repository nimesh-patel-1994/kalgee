using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Companies;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Tax;

// Shapes of the tax operations in docs/api-contract.yaml.

public static class TaxProblemCodes
{
    public const string RateNotInTaxMaster = "rate-not-in-tax-master";
    public const string InvalidTaxSplit = "invalid-tax-split";
}

/// <summary>Contract schema <c>TaxSystem</c>.</summary>
public sealed record TaxSystemDto(Guid Id, string Code, string Name, string CountryCode, string Currency);

/// <summary>Contract schema <c>TaxComponent</c>, also as it is stored in <c>tax_rates.components</c>.</summary>
public sealed record TaxComponentDto(string Code, decimal RatePercent, SupplyType AppliesTo);

/// <summary>Contract schema <c>TaxRate</c>.</summary>
public sealed record TaxRateDto(Guid Id, string SystemCode, string Code, string Name, decimal RatePercent, IReadOnlyList<TaxComponentDto> Components);

/// <summary>Contract schema <c>HsnCode</c>.</summary>
public sealed record HsnCodeDto(string Code, string Description);

/// <summary>Contract schema <c>CompanyTaxDefaults</c>.</summary>
public record CompanyTaxDefaultsDto(bool Configured, string TaxSystemCode, string Currency, bool PricesIncludeTax, long Version)
{
    public decimal? CgstRate { get; init; }

    public decimal? SgstRate { get; init; }

    public decimal? IgstRate { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>
/// Contract schema <c>CompanyTaxDefaultsSaved</c>. The constructor names every required field of the contract, which is what the
/// generated document marks as required. <c>ProductsUpdated</c>: products on the default that followed the change.
/// </summary>
public sealed record CompanyTaxDefaultsSavedDto(
    bool Configured, string TaxSystemCode, string Currency, bool PricesIncludeTax, long Version, int ProductsUpdated)
    : CompanyTaxDefaultsDto(Configured, TaxSystemCode, Currency, PricesIncludeTax, Version);

/// <summary>Contract schema <c>CompanyTaxDefaultsUpdate</c>.</summary>
public sealed record CompanyTaxDefaultsUpdateRequest
{
    public required decimal CgstRate { get; init; }

    public required decimal SgstRate { get; init; }

    public required decimal IgstRate { get; init; }

    public required bool PricesIncludeTax { get; init; }

    public required long Version { get; init; }
}

public sealed class CompanyTaxDefaultsUpdateRequestValidator : AbstractValidator<CompanyTaxDefaultsUpdateRequest>
{
    public CompanyTaxDefaultsUpdateRequestValidator()
    {
        // CGST and SGST are halves of an IGST rate with 2 decimals, so they take one more.
        RuleFor(r => r.CgstRate).InclusiveBetween(0, 50).Must(v => HasAtMost(v, 3)).WithMessage("CGST has at most 3 decimals.");
        RuleFor(r => r.SgstRate).InclusiveBetween(0, 50).Must(v => HasAtMost(v, 3)).WithMessage("SGST has at most 3 decimals.");
        RuleFor(r => r.IgstRate).InclusiveBetween(0, 100).Must(v => HasAtMost(v, 2)).WithMessage("IGST has at most 2 decimals.");
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }

    private static bool HasAtMost(decimal rate, int decimals) => decimal.Round(rate, decimals) == rate;
}

/// <summary>Contract schema <c>GstRates</c>.</summary>
public sealed record GstRatesDto(decimal CgstRate, decimal SgstRate, decimal IgstRate);

/// <summary>Contract schema <c>TaxRateChange</c>.</summary>
public sealed record TaxRateChangeDto(
    Guid Id, TaxRateChangeScope Scope, TaxRateChangeSource Source, GstRatesDto NewRates, int ProductsAffected, DateTimeOffset ChangedAt)
{
    public Guid? ProductId { get; init; }

    /// <summary>Always null until products exist (WB-1.4.1).</summary>
    public string? ProductName { get; init; }

    public GstRatesDto? OldRates { get; init; }

    public Guid? ChangedById { get; init; }

    public string? ChangedByName { get; init; }

    public bool ViaImpersonation { get; init; }
}

public sealed record TaxRateChangeQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, string? Scope);

/// <summary>Contract schema <c>PlaceOfSupplyRequest</c>.</summary>
public sealed record PlaceOfSupplyRequest
{
    public string? BuyerGstin { get; init; }

    public string? BuyerStateCode { get; init; }

    public string? SellerStateCode { get; init; }

    public decimal? Amount { get; init; }

    public decimal? RatePercent { get; init; }

    public bool? PricesIncludeTax { get; init; }

    public TaxType TaxType { get; init; } = TaxType.Taxable;
}

public enum GstComponentCode
{
    [JsonStringEnumMemberName("CGST")]
    Cgst,

    [JsonStringEnumMemberName("SGST")]
    Sgst,

    [JsonStringEnumMemberName("IGST")]
    Igst,
}

public sealed record PlaceOfSupplyComponentDto(GstComponentCode Code, decimal RatePercent)
{
    public decimal? Amount { get; init; }
}

/// <summary>Contract schema <c>PlaceOfSupplyResult</c>.</summary>
public sealed record PlaceOfSupplyResultDto(
    string SellerStateCode, string BuyerStateCode, string PlaceOfSupply, SupplyType SupplyType, IReadOnlyList<PlaceOfSupplyComponentDto> Components)
{
    public decimal? TaxableValue { get; init; }

    public decimal? TotalTax { get; init; }

    public decimal? Total { get; init; }
}

public sealed class PlaceOfSupplyRequestValidator : AbstractValidator<PlaceOfSupplyRequest>
{
    private const decimal MaxAmount = 10_000_000_000_000m;

    public PlaceOfSupplyRequestValidator()
    {
        RuleFor(r => r.BuyerGstin).ValidGstin().When(r => !string.IsNullOrWhiteSpace(r.BuyerGstin));
        RuleFor(r => r.BuyerStateCode)
            .Must(code => GstStates.Exists(code!.Trim())).WithMessage("Choose the state of the buyer.")
            .When(r => !string.IsNullOrWhiteSpace(r.BuyerStateCode));
        RuleFor(r => r.BuyerStateCode)
            .Must((r, _) => !string.IsNullOrWhiteSpace(r.BuyerGstin)).WithMessage("Send the GSTIN or the state of the buyer.")
            .When(r => string.IsNullOrWhiteSpace(r.BuyerStateCode));
        // A wrong GSTIN is reported on its field only.
        RuleFor(r => r.BuyerStateCode)
            .Must((r, code) => Gstin.Parse(r.BuyerGstin, out _) is not { } gstin || code!.Trim() == gstin.StateCode)
            .WithMessage("The state differs from the state of the GSTIN.")
            .When(r => !string.IsNullOrWhiteSpace(r.BuyerStateCode));
        RuleFor(r => r.SellerStateCode)
            .Must(code => GstStates.Exists(code!.Trim())).WithMessage("Choose the state of the seller.")
            .When(r => !string.IsNullOrWhiteSpace(r.SellerStateCode));
        RuleFor(r => r.Amount)
            .InclusiveBetween(0, MaxAmount)
            .Must(v => v is not { } amount || decimal.Round(amount, 2) == amount).WithMessage("The amount has at most 2 decimals.");
        RuleFor(r => r.RatePercent)
            .InclusiveBetween(0, 100)
            .Must(v => v is not { } rate || decimal.Round(rate, 2) == rate).WithMessage("The rate has at most 2 decimals.");
        RuleFor(r => r.TaxType).IsInEnum();
    }
}
