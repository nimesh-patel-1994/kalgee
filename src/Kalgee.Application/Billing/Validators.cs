using FluentValidation;

using Kalgee.Application.Companies;
using Kalgee.Domain.Users;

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

public sealed class EmailSettingsValidator : AbstractValidator<EmailSettingsDto>
{
    public EmailSettingsValidator()
    {
        RuleFor(e => e.Host).NotEmpty().MaximumLength(200)
            .Must(host => string.IsNullOrWhiteSpace(host) || Uri.CheckHostName(host.Trim()) != UriHostNameType.Unknown)
            .WithMessage("Enter a host name or address.");
        RuleFor(e => e.Port).InclusiveBetween(1, 65535);
        RuleFor(e => e.From).NotEmpty().MaximumLength(254)
            .Must(from => string.IsNullOrWhiteSpace(from) || EmailAddress.Normalize(from) is not null)
            .WithMessage("Enter a valid email address.");
        RuleFor(e => e.User).MaximumLength(200);
    }
}

public sealed class ProviderSettingsValidator : AbstractValidator<ProviderSettingsDto>
{
    public ProviderSettingsValidator()
    {
        RuleFor(p => p.Provider).NotNull().MaximumLength(50);
        RuleFor(p => p.SenderId).MaximumLength(50);
        RuleFor(p => p.BaseUrl).MaximumLength(300);
    }
}

public sealed class TaxTemplateValidator : AbstractValidator<TaxTemplateDto>
{
    public TaxTemplateValidator()
    {
        RuleFor(t => t.Name).NotEmpty().MaximumLength(50);
        RuleFor(t => t.Rate).GreaterThanOrEqualTo(0);
    }
}

public sealed class SecretWriteValidator : AbstractValidator<SecretWriteDto>
{
    public SecretWriteValidator()
    {
        RuleFor(s => s.Name).IsInEnum();
        RuleFor(s => s.Value).NotEmpty().Length(4, 500);
    }
}

public sealed class PlatformSettingsUpdateRequestValidator : AbstractValidator<PlatformSettingsUpdateRequest>
{
    public PlatformSettingsUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Billing!).SetValidator(new BillingSettingsValidator()).When(r => r.Billing is not null);
        RuleFor(r => r.Email!).SetValidator(new EmailSettingsValidator()).When(r => r.Email is not null);
        RuleFor(r => r.Sms!).SetValidator(new ProviderSettingsValidator()).When(r => r.Sms is not null);
        RuleFor(r => r.Whatsapp!).SetValidator(new ProviderSettingsValidator()).When(r => r.Whatsapp is not null);
        RuleFor(r => r.BankVerification!).SetValidator(new ProviderSettingsValidator()).When(r => r.BankVerification is not null);
        RuleFor(r => r.StorageProvider).IsInEnum();
        RuleFor(r => r.TaxTemplates!).Must(list => list.Count <= 20).WithMessage("Use at most 20 tax templates.")
            .When(r => r.TaxTemplates is not null);
        RuleForEach(r => r.TaxTemplates).NotNull().SetValidator(new TaxTemplateValidator());
        RuleFor(r => r.RetentionDays).InclusiveBetween(30, 3650);
        RuleFor(r => r.Secrets!)
            .Must(list => list.Count <= 10).WithMessage("Send at most 10 secrets.")
            .Must(list => list.OfType<SecretWriteDto>().GroupBy(s => s.Name).All(g => g.Count() == 1)).WithMessage("Send each secret once.")
            .When(r => r.Secrets is not null);
        RuleForEach(r => r.Secrets).NotNull().SetValidator(new SecretWriteValidator());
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
