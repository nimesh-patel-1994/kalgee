using System.Data.Common;
using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

public static class CategoryProblemCodes
{
    public const string CategoryNameTaken = "category-name-taken";
    public const string InvalidParent = "invalid-parent";
    public const string CategoryInUse = "category-in-use";
}

public enum ComplianceFieldType
{
    [JsonStringEnumMemberName("text")]
    Text,

    [JsonStringEnumMemberName("long-text")]
    LongText,

    [JsonStringEnumMemberName("choice")]
    Choice,
}

public sealed record ComplianceFieldDto(string Code, string Label, ComplianceFieldType Type, bool Required)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Choices { get; init; }
}

/// <summary>Contract schema <c>ComplianceProfile</c>.</summary>
public sealed record ComplianceProfileDto(ComplianceProfileCode Code, string Name, IReadOnlyList<ComplianceFieldDto> Fields);

public record GlobalCategoryWriteRequest
{
    public required string Name { get; init; }

    public Guid? ParentId { get; init; }

    public required ComplianceProfileCode ProfileCode { get; init; }
}

public sealed record GlobalCategoryUpdateRequest : GlobalCategoryWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>GlobalCategory</c>.</summary>
public sealed record GlobalCategoryDto(Guid Id, string Name, ComplianceProfileCode ProfileCode, long Version)
{
    public Guid? ParentId { get; init; }
}

public sealed record GlobalCategoryQuery(int? Page, int? PageSize, string? Q, Guid? ParentId);

public sealed class GlobalCategoryWriteRequestValidator : AbstractValidator<GlobalCategoryWriteRequest>
{
    public GlobalCategoryWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(GlobalCategory.MaxNameLength);
        RuleFor(r => r.ProfileCode).IsInEnum();
    }
}

public sealed class GlobalCategoryUpdateRequestValidator : AbstractValidator<GlobalCategoryUpdateRequest>
{
    public GlobalCategoryUpdateRequestValidator()
    {
        Include(new GlobalCategoryWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

/// <summary>The global category master (TS-011 step 6).</summary>
public sealed class GlobalCategoryService
{
    private readonly IAppDbContext _db;

    public GlobalCategoryService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>By name; <c>parentId</c> narrows the list to the sub-categories of one category.</summary>
    public async Task<PageResult<GlobalCategoryDto>> ListAsync(GlobalCategoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var categories = _db.GlobalCategories.AsNoTracking();
        if (query.ParentId is { } parentId)
        {
            categories = categories.Where(c => c.ParentId == parentId);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(query.Q) is { } term)
        {
            categories = categories.Where(c => c.Name.ToLower().Contains(term));
        }

        var total = await categories.LongCountAsync(cancellationToken);
        var rows = await categories.OrderBy(c => c.Name.ToLower()).ThenBy(c => c.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<GlobalCategoryDto>.From([.. rows.Select(ToDto)], page, total);
    }

    public Task<GlobalCategoryDto> CreateAsync(GlobalCategoryWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return InLockAsync(
            async () =>
            {
                var category = new GlobalCategory { Name = request.Name.Trim(), ParentId = request.ParentId, ProfileCode = request.ProfileCode };
                await EnsureParentAsync(category, cancellationToken);
                await EnsureNameFreeAsync(category, cancellationToken);
                _db.GlobalCategories.Add(category);
                return category;
            },
            cancellationToken);
    }

    /// <summary>A category that a company has categories under cannot get a parent.</summary>
    public async Task<GlobalCategoryDto> UpdateAsync(Guid categoryId, GlobalCategoryUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return await InLockAsync(
                async () =>
                {
                    var category = await FindAsync(categoryId, cancellationToken);
                    RowVersion.Ensure(category, request.Version);
                    category.Name = request.Name.Trim();
                    category.ParentId = request.ParentId;
                    category.ProfileCode = request.ProfileCode;
                    await EnsureParentAsync(category, cancellationToken);
                    await EnsureNameFreeAsync(category, cancellationToken);
                    return category;
                },
                cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: "23001" })
        {
            // Raised by the trigger trg_global_categories_stays_top, so no company's rows are read here (TS-013 step 8).
            throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "A company has categories under it, so it stays top-level.");
        }
    }

    /// <summary>Refused while it has sub-categories, or while a company has a category under it.</summary>
    public async Task DeleteAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        try
        {
            await InLockAsync(
                async () =>
                {
                    var category = await FindAsync(categoryId, cancellationToken);
                    if (await _db.GlobalCategories.AnyAsync(c => c.ParentId == categoryId, cancellationToken))
                    {
                        throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "Delete or move its sub-categories first.");
                    }

                    _db.GlobalCategories.Remove(category);
                    return category;
                },
                cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: "23503" })
        {
            // The foreign key of the companies' categories, so no company's rows are read here (TS-013 step 8).
            throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "A company has categories under it.");
        }
    }

    /// <summary>One category write at a time, so that the checks on parents and names still hold when the row is saved.</summary>
    private async Task<GlobalCategoryDto> InLockAsync(Func<Task<GlobalCategory>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.LockGlobalCategoriesAsync(cancellationToken);
        var category = await change();
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToDto(category);
    }

    private async Task<GlobalCategory> FindAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await _db.GlobalCategories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken) ?? throw new NotFoundException();

    /// <summary>Two levels: the parent is another, top-level category, and a category with sub-categories stays top-level.</summary>
    private async Task EnsureParentAsync(GlobalCategory category, CancellationToken cancellationToken)
    {
        if (category.ParentId is not { } parentId)
        {
            return;
        }

        if (parentId == category.Id
            || !await _db.GlobalCategories.AnyAsync(c => c.Id == parentId && c.ParentId == null, cancellationToken)
            || await _db.GlobalCategories.AnyAsync(c => c.ParentId == category.Id, cancellationToken))
        {
            throw new BusinessRuleException(CategoryProblemCodes.InvalidParent, "Categories have two levels: choose another top-level category as the parent.");
        }
    }

    /// <summary>Unique under its parent without regard to case (<c>ux_global_categories_parent_name</c>).</summary>
    private async Task EnsureNameFreeAsync(GlobalCategory category, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (await _db.GlobalCategories.AnyAsync(
            c => c.Id != category.Id && c.ParentId == category.ParentId && c.Name.ToLower() == category.Name.ToLower(), cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(CategoryProblemCodes.CategoryNameTaken, "Another category here already has this name.");
        }
    }

    private static GlobalCategoryDto ToDto(GlobalCategory c) => new(c.Id, c.Name, c.ProfileCode, c.Version) { ParentId = c.ParentId };
}
