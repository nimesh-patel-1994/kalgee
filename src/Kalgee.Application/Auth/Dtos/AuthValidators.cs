using FluentValidation;

using Kalgee.Domain.Users;

namespace Kalgee.Application.Auth.Dtos;

// Limits follow docs/api-contract.yaml (SEC-BE-007).

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Identifier).NotEmpty().Length(3, 254);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
        RuleFor(r => r.ClientType).IsInEnum();
        RuleFor(r => r.Device).NotNull();
        When(r => r.Device is not null, () =>
        {
            RuleFor(r => r.Device.Name).NotEmpty().MaximumLength(100);
            RuleFor(r => r.Device.Platform).IsInEnum();
            // A web client is the browser; a mobile client is the Android or iOS app (the refresh token transport depends on it).
            RuleFor(r => r.Device.Platform)
                .Must((request, platform) => (request.ClientType == ClientType.Web) == (platform == DevicePlatform.Web))
                .When(r => Enum.IsDefined(r.ClientType) && Enum.IsDefined(r.Device.Platform))
                .WithMessage("device.platform must be web for clientType web, and android or ios for clientType mobile.");
            RuleFor(r => r.Device.AppVersion).MaximumLength(32);
            RuleFor(r => r.Device.PushToken).MaximumLength(4096);
            RuleFor(r => r.Device.PushProvider).IsInEnum();
            RuleFor(r => r.Device.PushProvider).NotNull().When(r => !string.IsNullOrEmpty(r.Device.PushToken))
                .WithMessage("device.pushProvider is required with device.pushToken.");
        });
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator()
    {
        RuleFor(r => r.RefreshToken).MaximumLength(128);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(r => r.Identifier).NotEmpty().Length(3, 254);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().Length(20, 128);
        RuleFor(r => r.NewPassword).NotEmpty().Length(PasswordPolicy.MinLength, PasswordPolicy.MaxLength);
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
        RuleFor(r => r.NewPassword).NotEmpty().Length(PasswordPolicy.MinLength, PasswordPolicy.MaxLength);
    }
}

public sealed class PushTokenRequestValidator : AbstractValidator<PushTokenRequest>
{
    public PushTokenRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().Length(10, 4096);
        RuleFor(r => r.Provider).IsInEnum();
    }
}
