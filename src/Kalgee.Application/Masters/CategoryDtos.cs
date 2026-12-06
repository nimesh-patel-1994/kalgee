using FluentValidation;

using Kalgee.Domain.Masters;
using Kalgee.Domain.Platform;

namespace Kalgee.Application.Masters;

// Shapes of the category operations in docs/api-contract.yaml.

public static class CompanyCategoryProblemCodes
{
    public const string GlobalCategoryReadOnly = "global-category-read-only";
}

public record CategoryWriteRequest
{
    public required string Name { get; init; }

    /// <summary>An own or a global top-level category.</summary>
    public Guid? ParentId { get; init; }

    public required ComplianceProfileCode ProfileCode { get; init; }
}

public sealed record CategoryUpdateRequest : CategoryWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>Category</c>.</summary>
public sealed record CategoryDto(Guid Id, string Name, bool IsGlobal, ComplianceProfileCode ProfileCode)
{
    public Guid? ParentId { get; init; }

    public string? ParentName { get; init; }

    /// <summary>Null for a global category.</summary>
    public long? Version { get; init; }
}

public sealed record CategoryQuery(int? Page, int? PageSize, string? Q, string? Scope, Guid? ParentId, bool? TopLevelOnly);

public sealed class CategoryWriteRequestValidator : AbstractValidator<CategoryWriteRequest>
{
    public CategoryWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Category.MaxNameLength);
        RuleFor(r => r.ProfileCode).IsInEnum();
    }
}

public sealed class CategoryUpdateRequestValidator : AbstractValidator<CategoryUpdateRequest>
{
    public CategoryUpdateRequestValidator()
    {
        Include(new CategoryWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
