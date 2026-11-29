using FluentValidation;

using Kalgee.Application.Companies;

namespace Kalgee.Application.Billing;

public sealed class BillingSettingsValidator : AbstractValidator<BillingSettingsDto>
{
    public BillingSettingsValidator()
    {
        RuleFor(b => b.LegalName).NotEmpty().MaximumLength(200);
        RuleFor(b => b.Gstin).ValidGstin();
        RuleFor(b => b.Address).NotEmpty().MaximumLength(500);
        RuleFor(b => b.Sac).NotEmpty().Matches(@"^[0-9]{4,8}\z").WithMessage("Enter the SAC code (4 to 8 digits).");
        RuleFor(b => b.TaxRate).InclusiveBetween(0, 100)
            .Must(rate => decimal.Round(rate, 2) == rate).WithMessage("Use at most two decimal places.");
        RuleFor(b => b.InvoicePrefix).NotEmpty().Matches(@"^[A-Z0-9]{1,5}\z").WithMessage("Use 1 to 5 capital letters or digits.");
    }
}

public sealed class PlatformSettingsUpdateRequestValidator : AbstractValidator<PlatformSettingsUpdateRequest>
{
    private const string NotYet = "This section cannot be saved yet.";

    public PlatformSettingsUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Billing!).SetValidator(new BillingSettingsValidator()).When(r => r.Billing is not null);

        // Only billing is stored until BE-032; refused rather than silently dropped.
        RuleFor(r => r.Email).Null().WithMessage(NotYet);
        RuleFor(r => r.Sms).Null().WithMessage(NotYet);
        RuleFor(r => r.Whatsapp).Null().WithMessage(NotYet);
        RuleFor(r => r.StorageProvider).Null().WithMessage(NotYet);
        RuleFor(r => r.BankVerification).Null().WithMessage(NotYet);
        RuleFor(r => r.TaxTemplates).Null().WithMessage(NotYet);
        RuleFor(r => r.RetentionDays).Null().WithMessage(NotYet);
    }
}

public sealed class ManualPaymentRequestValidator : AbstractValidator<ManualPaymentRequest>
{
    public ManualPaymentRequestValidator()
    {
        RuleFor(r => r.Method).IsInEnum();
        RuleFor(r => r.Reference).NotEmpty().MaximumLength(100);
        RuleFor(r => r.PaidOn).GreaterThanOrEqualTo(new DateOnly(2000, 1, 1));
        RuleFor(r => r.Amount).GreaterThanOrEqualTo(0);
    }
}

public sealed class IssueInvoiceRequestValidator : AbstractValidator<IssueInvoiceRequest>
{
    public IssueInvoiceRequestValidator()
    {
        RuleFor(r => r.CompanyId).NotEmpty();
        RuleFor(r => r.PeriodStart).InclusiveBetween(new DateOnly(2000, 1, 1), new DateOnly(2100, 12, 31));
    }
}
