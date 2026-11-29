using FluentValidation;

using Kalgee.Domain.Access;
using Kalgee.Domain.Users;

namespace Kalgee.Application.Access;

// Shapes of the roles, modules and permission operations in docs/api-contract.yaml.

public sealed record ModulePermissionDto(string Module, IReadOnlyList<PermissionAction> Actions);

public sealed record ModuleDto(string Code, string Name, IReadOnlyList<PermissionAction> AllowedActions);

public sealed record MyPermissionsDto(RoleKind RoleKind, IReadOnlyList<ModulePermissionDto> Permissions, IReadOnlyList<string> EnabledModules)
{
    public bool Impersonating { get; init; }
}

public sealed record RoleWriteRequest(string Name, IReadOnlyList<ModulePermissionDto> Permissions, string? Description = null);

public sealed record RoleUpdateRequest(string Name, IReadOnlyList<ModulePermissionDto> Permissions, string? Description = null)
{
    public required long Version { get; init; }
}

public sealed record RoleSummaryDto(Guid Id, string Name, int UserCount)
{
    public bool IsSystem { get; init; }

    public string? Description { get; init; }
}

public sealed record RoleDto(Guid Id, string Name, int UserCount, IReadOnlyList<ModulePermissionDto> Permissions, long Version)
{
    public bool IsSystem { get; init; }

    public string? Description { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed class ModulePermissionValidator : AbstractValidator<ModulePermissionDto>
{
    public ModulePermissionValidator()
    {
        RuleFor(p => p.Module).NotEmpty().MaximumLength(64);
        RuleFor(p => p.Actions).NotNull();
        RuleForEach(p => p.Actions).IsInEnum();
    }
}

public sealed class RoleWriteRequestValidator : AbstractValidator<RoleWriteRequest>
{
    public RoleWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Role.MaxNameLength);
        RuleFor(r => r.Description).MaximumLength(Role.MaxDescriptionLength);
        RuleFor(r => r.Permissions).NotNull().Must(p => p is null || p.Count <= PermissionRules.MaxEntries)
            .WithMessage($"At most {PermissionRules.MaxEntries} entries are allowed.");
        RuleForEach(r => r.Permissions).NotNull().SetValidator(new ModulePermissionValidator());
    }
}

public sealed class RoleUpdateRequestValidator : AbstractValidator<RoleUpdateRequest>
{
    public RoleUpdateRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Role.MaxNameLength);
        RuleFor(r => r.Description).MaximumLength(Role.MaxDescriptionLength);
        RuleFor(r => r.Permissions).NotNull().Must(p => p is null || p.Count <= PermissionRules.MaxEntries)
            .WithMessage($"At most {PermissionRules.MaxEntries} entries are allowed.");
        RuleForEach(r => r.Permissions).NotNull().SetValidator(new ModulePermissionValidator());
    }
}
