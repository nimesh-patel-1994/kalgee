using System.Runtime.CompilerServices;

using FluentValidation;

using Kalgee.Application.Companies;
using Kalgee.Application.Secrets;
using Kalgee.Domain.CompanySetup;

namespace Kalgee.Application.CompanySetup;

// Shapes of the company profile and settings operations in docs/api-contract.yaml.

/// <summary>An edit that applies only the properties that were sent, also those sent as null to clear them.</summary>
public abstract record PartialUpdate
{
    private readonly HashSet<string> _sent = [];

    public bool Has(string property) => _sent.Contains(property);

    protected void Sent([CallerMemberName] string property = "") => _sent.Add(property);
}

/// <summary>Contract schema <c>CompanyProfile</c>.</summary>
public sealed record CompanyProfileDto(
    Guid Id,
    string Name,
    string Gstin,
    string Pan,
    string StateCode,
    string StateName,
    AddressDto Address,
    string ContactEmail,
    string ContactPhone,
    string Currency,
    string Timezone,
    int FyStartMonth,
    long Version)
{
    public Guid? LogoFileId { get; init; }
}

/// <summary>A field left out stays as it is; <c>logoFileId</c> sent as null removes the logo.</summary>
public sealed record CompanyProfileUpdateRequest : PartialUpdate
{
    private Guid? _logoFileId;

    public required long Version { get; init; }

    public string? Name { get; init; }

    public Guid? LogoFileId
    {
        get => _logoFileId;
        set
        {
            _logoFileId = value;
            Sent();
        }
    }

    public AddressDto? Address { get; init; }

    public string? ContactEmail { get; init; }

    public string? ContactPhone { get; init; }
}

/// <summary>Contract schema <c>CompanyBank</c>.</summary>
public sealed record CompanyBankDto(SecretMaskDto AccountNumber)
{
    public string? BankName { get; init; }

    public string? Branch { get; init; }

    public string? Ifsc { get; init; }

    public string? AccountHolder { get; init; }
}

/// <summary>Contract schema <c>StockRules</c>.</summary>
public sealed record StockRulesDto(bool Fefo, bool NegativeStockAllowed);

/// <summary>Contract schema <c>CompanySettings</c>.</summary>
public sealed record CompanySettingsDto(
    CompanyBankDto Bank,
    InvoiceTemplate InvoiceTemplate,
    string InvoicePrefix,
    string InvoiceNumberExample,
    IReadOnlyList<int> ExpiryAlertDays,
    decimal ApprovalValue,
    int EffectiveIdleTimeoutMinutes,
    RmcPriceBasis RmcPriceBasis,
    StockRulesDto StockRules,
    long Version)
{
    public string? FssaiLicenceNumber { get; init; }

    public int? IdleTimeoutMinutes { get; init; }

    public decimal? PoApprovalValue { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }

    public string? InvoiceTerms { get; init; }

    public string? UpiId { get; init; }

    public bool PrintBankOnInvoice { get; init; }
}

/// <summary>Only the fields that are sent change; a text or the idle timeout sent as null is cleared.</summary>
public sealed record CompanySettingsUpdateRequest : PartialUpdate
{
    private string? _fssaiLicenceNumber;
    private string? _bankName;
    private string? _branch;
    private string? _ifsc;
    private string? _accountHolder;
    private int? _idleTimeoutMinutes;
    private decimal? _poApprovalValue;
    private string? _invoiceTerms;
    private string? _upiId;

    public required long Version { get; init; }

    public string? FssaiLicenceNumber
    {
        get => _fssaiLicenceNumber;
        set
        {
            _fssaiLicenceNumber = value;
            Sent();
        }
    }

    public string? BankName
    {
        get => _bankName;
        set
        {
            _bankName = value;
            Sent();
        }
    }

    public string? Branch
    {
        get => _branch;
        set
        {
            _branch = value;
            Sent();
        }
    }

    public string? Ifsc
    {
        get => _ifsc;
        set
        {
            _ifsc = value;
            Sent();
        }
    }

    public string? AccountHolder
    {
        get => _accountHolder;
        set
        {
            _accountHolder = value;
            Sent();
        }
    }

    /// <summary>Write-only: goes to the secret store and is never returned. Left out or null keeps the saved one.</summary>
    public string? BankAccountNumber { get; init; }

    public InvoiceTemplate? InvoiceTemplate { get; init; }

    public string? InvoicePrefix { get; init; }

    public IReadOnlyList<int>? ExpiryAlertDays { get; init; }

    public decimal? ApprovalValue { get; init; }

    public decimal? PoApprovalValue
    {
        get => _poApprovalValue;
        set
        {
            _poApprovalValue = value;
            Sent();
        }
    }

    public int? IdleTimeoutMinutes
    {
        get => _idleTimeoutMinutes;
        set
        {
            _idleTimeoutMinutes = value;
            Sent();
        }
    }

    public RmcPriceBasis? RmcPriceBasis { get; init; }

    public string? InvoiceTerms
    {
        get => _invoiceTerms;
        set
        {
            _invoiceTerms = value;
            Sent();
        }
    }

    public string? UpiId
    {
        get => _upiId;
        set
        {
            _upiId = value;
            Sent();
        }
    }

    public bool? PrintBankOnInvoice { get; init; }
}

public sealed class CompanyProfileUpdateRequestValidator : AbstractValidator<CompanyProfileUpdateRequest>
{
    public CompanyProfileUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).When(r => r.Name is not null);
        RuleFor(r => r.Address!).SetValidator(new AddressValidator()).When(r => r.Address is not null);
        RuleFor(r => r.ContactEmail).ValidEmail().When(r => r.ContactEmail is not null);
        RuleFor(r => r.ContactPhone).ValidPhone().When(r => r.ContactPhone is not null);
    }
}

public sealed class CompanySettingsUpdateRequestValidator : AbstractValidator<CompanySettingsUpdateRequest>
{
    public CompanySettingsUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.FssaiLicenceNumber).Matches(@"^[0-9]{14}\z").WithMessage("Enter the 14-digit FSSAI licence number.")
            .When(r => r.FssaiLicenceNumber is not null);
        RuleFor(r => r.BankName).MaximumLength(CompanySettings.MaxBankNameLength);
        RuleFor(r => r.Branch).MaximumLength(CompanySettings.MaxBankNameLength);
        RuleFor(r => r.Ifsc).Matches(@"^[A-Z]{4}0[A-Z0-9]{6}\z").WithMessage("Enter an 11-character IFSC, for example ABCD0123456.")
            .When(r => r.Ifsc is not null);
        RuleFor(r => r.AccountHolder).MaximumLength(CompanySettings.MaxHolderLength);
        RuleFor(r => r.BankAccountNumber).Matches(@"^[0-9]{9,18}\z").WithMessage("Enter an account number of 9 to 18 digits.")
            .When(r => r.BankAccountNumber is not null);
        RuleFor(r => r.InvoiceTemplate).IsInEnum();
        RuleFor(r => r.InvoicePrefix).Matches(@"^[A-Z0-9]{1,5}\z").WithMessage("Enter 1 to 5 capital letters or digits.")
            .When(r => r.InvoicePrefix is not null);
        RuleFor(r => r.ExpiryAlertDays)
            .Must(days => days!.Count is >= 1 and <= CompanySettings.MaxAlertSteps
                && days.Distinct().Count() == days.Count
                && days.All(d => d is >= 1 and <= CompanySettings.MaxAlertDays))
            .WithMessage("Enter 1 to 3 different numbers of days from 1 to 365.")
            .When(r => r.ExpiryAlertDays is not null);
        RuleFor(r => r.ApprovalValue)
            .Must(v => v is >= 0 and <= CompanySettings.MaxApprovalValue && decimal.Round(v.Value, 2) == v.Value)
            .WithMessage("Enter an amount from 0 to 99999999 with at most 2 decimals.")
            .When(r => r.ApprovalValue is not null);
        RuleFor(r => r.PoApprovalValue)
            .Must(v => v is >= 0 and <= CompanySettings.MaxApprovalValue && decimal.Round(v.Value, 2) == v.Value)
            .WithMessage("Enter an amount from 0 to 99999999 with at most 2 decimals.")
            .When(r => r.PoApprovalValue is not null);
        RuleFor(r => r.IdleTimeoutMinutes)
            .InclusiveBetween(CompanySettings.MinIdleTimeoutMinutes, CompanySettings.MaxIdleTimeoutMinutes)
            .When(r => r.IdleTimeoutMinutes is not null);
        RuleFor(r => r.RmcPriceBasis).IsInEnum();
        RuleFor(r => r.InvoiceTerms).MaximumLength(CompanySettings.MaxTermsLength);
        RuleFor(r => r.UpiId).Matches(CompanySettings.UpiIdPattern).MaximumLength(CompanySettings.MaxUpiIdLength)
            .WithMessage("Enter a UPI ID, for example shop@okbank.")
            .When(r => !string.IsNullOrEmpty(r.UpiId));
    }
}
