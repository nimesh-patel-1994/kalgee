using FluentValidation;

using Kalgee.Domain.Companies;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

namespace Kalgee.Application.Companies;

/// <summary>The field rules shared by create and edit (SEC-BE-007).</summary>
internal static class CompanyRules
{
    public const string PanMismatch = "The PAN must equal characters 3 to 12 of the GSTIN.";

    public static IRuleBuilderOptions<T, string?> ValidGstin<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => Gstin.Parse(value, out _) is not null)
            .WithMessage((request, value) =>
            {
                _ = Gstin.Parse(value, out var error);
                return error switch
                {
                    GstinError.StateCode => "The first two characters of the GSTIN are not a GST state code.",
                    GstinError.CheckCharacter => "The check character of the GSTIN is wrong. Check the number.",
                    _ => "Enter a 15-character GSTIN.",
                };
            });

    public static IRuleBuilderOptions<T, string?> ValidPan<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => Pan.Parse(value) is not null).WithMessage("Enter a 10-character PAN, for example AAAAA0000A.");

    public static IRuleBuilderOptions<T, string?> ValidEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => EmailAddress.Normalize(value) is not null).WithMessage("Enter a valid email address.");

    public static IRuleBuilderOptions<T, string?> ValidPhone<T>(this IRuleBuilder<T, string?> rule) =>
        rule.NotEmpty().Matches(@"^(?=.*[0-9])[0-9+ ()-]{6,16}\z").WithMessage("Enter a phone number of 6 to 16 characters.");

    public static IRuleBuilderOptions<T, string?> ValidCurrency<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches(@"^[A-Za-z]{3}\z").WithMessage("Enter a three-letter currency code.");

    public static IRuleBuilderOptions<T, string?> ValidTimezone<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => value is { Length: <= 64 } && TimeZoneInfo.TryFindSystemTimeZoneById(value, out var zone) && zone.HasIanaId)
            .WithMessage("Enter a time zone name, for example Asia/Kolkata.");
}

public sealed class AddressValidator : AbstractValidator<AddressDto>
{
    public AddressValidator()
    {
        RuleFor(a => a.Line1).NotEmpty().MaximumLength(200);
        RuleFor(a => a.Line2).MaximumLength(200);
        RuleFor(a => a.City).NotEmpty().MaximumLength(100);
        RuleFor(a => a.Pincode).NotEmpty().Matches(@"^[1-9][0-9]{5}\z").WithMessage("Enter a 6-digit pincode.");
    }
}

public sealed class CompanyCreateRequestValidator : AbstractValidator<CompanyCreateRequest>
{
    public CompanyCreateRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Gstin).ValidGstin();
        RuleFor(r => r.Pan).ValidPan();
        RuleFor(r => r.Pan)
            .Must((request, pan) => Pan.Parse(pan)!.Matches(Gstin.Parse(request.Gstin, out _)!))
            .WithMessage(CompanyRules.PanMismatch)
            .When(r => Pan.Parse(r.Pan) is not null && Gstin.Parse(r.Gstin, out _) is not null);
        RuleFor(r => r.Address).NotNull().SetValidator(new AddressValidator());
        RuleFor(r => r.ContactEmail).ValidEmail();
        RuleFor(r => r.ContactPhone).ValidPhone();
        RuleFor(r => r.Currency).ValidCurrency().When(r => r.Currency is not null);
        RuleFor(r => r.Timezone).ValidTimezone().When(r => r.Timezone is not null);
        RuleFor(r => r.FyStartMonth).InclusiveBetween(1, 12);
        RuleFor(r => r.InitialStatus).IsInEnum();
    }
}

/// <summary>That the corrected PAN and GSTIN agree needs the stored values, so <see cref="CompanyService"/> checks it.</summary>
public sealed class CompanyUpdateRequestValidator : AbstractValidator<CompanyUpdateRequest>
{
    public CompanyUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).When(r => r.Name is not null);
        RuleFor(r => r.Gstin).ValidGstin().When(r => r.Gstin is not null);
        RuleFor(r => r.Pan).ValidPan().When(r => r.Pan is not null);
        RuleFor(r => r.Address!).SetValidator(new AddressValidator()).When(r => r.Address is not null);
        RuleFor(r => r.ContactEmail).ValidEmail().When(r => r.ContactEmail is not null);
        RuleFor(r => r.ContactPhone).ValidPhone().When(r => r.ContactPhone is not null);
        RuleFor(r => r.Currency).ValidCurrency().When(r => r.Currency is not null);
        RuleFor(r => r.Timezone).ValidTimezone().When(r => r.Timezone is not null);
        RuleFor(r => r.FyStartMonth).InclusiveBetween(1, 12);
    }
}

public sealed class CompanyStatusChangeRequestValidator : AbstractValidator<CompanyStatusChangeRequest>
{
    public CompanyStatusChangeRequestValidator()
    {
        RuleFor(r => r.Action).IsInEnum();
        RuleFor(r => r.Reason).Must(reason => reason?.Trim().Length is >= 3 and <= CompanyStatusChange.MaxReasonLength)
            .WithMessage($"Enter a reason of 3 to {CompanyStatusChange.MaxReasonLength} characters.");
    }
}

public sealed class CompanyAdminCreateRequestValidator : AbstractValidator<CompanyAdminCreateRequest>
{
    public CompanyAdminCreateRequestValidator()
    {
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(120);
        RuleFor(r => r.Email).NotEmpty().MaximumLength(254);
        RuleFor(r => r.Mobile).MaximumLength(16);
        RuleFor(r => r.AdminRoleId).NotEmpty();
    }
}

public sealed class CompanyAdminUpdateRequestValidator : AbstractValidator<CompanyAdminUpdateRequest>
{
    public CompanyAdminUpdateRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(120).When(r => r.FullName is not null);
        RuleFor(r => r.Email).NotEmpty().MaximumLength(254).When(r => r.Email is not null);
        RuleFor(r => r.Mobile).MaximumLength(16);
        RuleFor(r => r.AdminRoleId).NotEmpty().When(r => r.AdminRoleId is not null);
    }
}

public sealed class ImpersonationStartRequestValidator : AbstractValidator<ImpersonationStartRequest>
{
    public ImpersonationStartRequestValidator()
    {
        RuleFor(r => r.Reason).Must(reason => reason?.Trim().Length is >= 3 and <= 500)
            .WithMessage("Enter a reason of 3 to 500 characters.");
    }
}
