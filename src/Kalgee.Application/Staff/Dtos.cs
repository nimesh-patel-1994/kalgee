using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Domain.Users;

namespace Kalgee.Application.Staff;

// Shapes of the staff operations in docs/api-contract.yaml.

public sealed record RoleRefDto(Guid Id, string Name);

public sealed record StaffSummaryDto(Guid Id, string FullName, string Email, UserStatus Status, IReadOnlyList<RoleRefDto> Roles)
{
    public string? Mobile { get; init; }

    public DateTimeOffset? LastLoginAt { get; init; }
}

public sealed record StaffDto(Guid Id, string FullName, string Email, UserStatus Status, IReadOnlyList<RoleRefDto> Roles, long Version)
{
    public string? Mobile { get; init; }

    public DateTimeOffset? LastLoginAt { get; init; }

    public Guid? PhotoFileId { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed record StaffCreateRequest(string FullName, string Email, IReadOnlyList<Guid> RoleIds, string? Mobile = null, Guid? PhotoFileId = null);

/// <summary>A field left out stays as it is; <c>mobile</c> and <c>photoFileId</c> sent as null are removed.</summary>
public sealed record StaffUpdateRequest
{
    private string? _mobile;
    private Guid? _photoFileId;

    public required long Version { get; init; }

    public string? FullName { get; init; }

    public string? Email { get; init; }

    public IReadOnlyList<Guid>? RoleIds { get; init; }

    public string? Mobile
    {
        get => _mobile;
        set
        {
            _mobile = value;
            HasMobile = true;
        }
    }

    public Guid? PhotoFileId
    {
        get => _photoFileId;
        set
        {
            _photoFileId = value;
            HasPhotoFileId = true;
        }
    }

    [JsonIgnore]
    public bool HasMobile { get; private set; }

    [JsonIgnore]
    public bool HasPhotoFileId { get; private set; }
}

public sealed record VersionOnlyRequest
{
    public required long Version { get; init; }
}

public sealed class StaffCreateRequestValidator : AbstractValidator<StaffCreateRequest>
{
    public const int MaxRoles = 10;

    public StaffCreateRequestValidator()
    {
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(120);
        RuleFor(r => r.Email).NotEmpty().MaximumLength(254);
        RuleFor(r => r.Mobile).MaximumLength(16);
        RuleFor(r => r.RoleIds).NotEmpty().Must(ids => ids is null || ids.Count <= MaxRoles).WithMessage($"At most {MaxRoles} roles are allowed.");
    }
}

public sealed class StaffUpdateRequestValidator : AbstractValidator<StaffUpdateRequest>
{
    public StaffUpdateRequestValidator()
    {
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(120).When(r => r.FullName is not null);
        RuleFor(r => r.Email).NotEmpty().MaximumLength(254).When(r => r.Email is not null);
        RuleFor(r => r.Mobile).MaximumLength(16);
        RuleFor(r => r.RoleIds).NotEmpty().Must(ids => ids is null || ids.Count <= StaffCreateRequestValidator.MaxRoles)
            .WithMessage($"At most {StaffCreateRequestValidator.MaxRoles} roles are allowed.")
            .When(r => r.RoleIds is not null);
    }
}

public sealed class VersionOnlyRequestValidator : AbstractValidator<VersionOnlyRequest>
{
    public VersionOnlyRequestValidator()
    {
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
