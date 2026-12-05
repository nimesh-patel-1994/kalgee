using FluentValidation;

using Kalgee.Domain.Platform;

namespace Kalgee.Application.Platform.Offboarding;

/// <summary>Contract schema <c>OffboardingStart</c>.</summary>
public sealed record OffboardingStartRequest
{
    public required string ConfirmName { get; init; }

    public required string Reason { get; init; }

    public int? RetentionDays { get; init; }
}

/// <summary>Contract schema <c>OffboardingRequest</c>.</summary>
public sealed record OffboardingRequestDto(
    Guid Id, Guid CompanyId, string CompanyName, OffboardingStatus Status, DateOnly RetentionUntil, DateTimeOffset RequestedAt)
{
    public string? Reason { get; init; }

    public DateTimeOffset? ExportedAt { get; init; }

    public DateTimeOffset? DeletedAt { get; init; }
}

public sealed class OffboardingStartRequestValidator : AbstractValidator<OffboardingStartRequest>
{
    public OffboardingStartRequestValidator()
    {
        RuleFor(r => r.ConfirmName).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(OffboardingRequest.MaxReasonLength);
        RuleFor(r => r.RetentionDays).InclusiveBetween(30, 3650);
    }
}

public static class OffboardingProblemCodes
{
    public const string Open = "offboarding-open";
    public const string NotOpen = "offboarding-not-open";
    public const string NameMismatch = "name-mismatch";
    public const string ExportNotReady = "export-not-ready";
}

/// <summary>Where the files of offboarding are kept.</summary>
public static class OffboardingFiles
{
    /// <summary>One export per request, so a repeated attempt replaces it and the deletion always knows where it is.</summary>
    public static string ExportKey(Guid requestId) => $"offboarding/{requestId:N}.zip";
}
