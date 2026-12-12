using System.Data.Common;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Platform;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kalgee.Application.Masters;

/// <summary>
/// The categories of a company beside the global ones, which are read-only here (TS-013 steps 4 to 7). Writes run one at a time per
/// company, so that the checks on levels and names still hold when the row is saved.
/// </summary>
public sealed class CategoryService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public CategoryService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    /// <summary>TS-013.Q1: own and global categories as one list by name.</summary>
    public async Task<PageResult<CategoryDto>> ListAsync(CategoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var scope = query.Scope ?? "all";
        if (scope is not ("all" or "own" or "global"))
        {
            throw new ValidationFailedException("scope", "scope must be all, own or global.");
        }

        var own = _db.Categories.AsNoTracking();
        var global = _db.GlobalCategories.AsNoTracking();
        if (query.ParentId is { } parentId)
        {
            own = own.Where(c => c.ParentId == parentId || c.GlobalParentId == parentId);
            global = global.Where(c => c.ParentId == parentId);
        }

        if (query.TopLevelOnly is true)
        {
            own = own.Where(c => c.ParentId == null && c.GlobalParentId == null);
            global = global.Where(c => c.ParentId == null);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(query.Q) is { } term)
        {
            own = Named(own, term);
            global = global.Where(c => c.Name.ToLower().Contains(term));
        }

        var total = (scope == "global" ? 0 : await own.LongCountAsync(cancellationToken))
            + (scope == "own" ? 0 : await global.LongCountAsync(cancellationToken));
        var ownRows = own.Select(c => new CategoryRow
        {
            Id = c.Id,
            Name = c.Name,
            ParentId = c.ParentId ?? c.GlobalParentId,
            ProfileCode = c.ProfileCode,
            IsGlobal = false,
        });
        var globalRows = global.Select(c => new CategoryRow
        {
            Id = c.Id,
            Name = c.Name,
            ParentId = c.ParentId,
            ProfileCode = c.ProfileCode,
            IsGlobal = true,
        });
        var rows = scope switch
        {
            "own" => ownRows,
            "global" => globalRows,
            _ => ownRows.Concat(globalRows),
        };
        var items = await rows.OrderBy(c => c.Name.ToLower()).ThenBy(c => c.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<CategoryDto>.From(await WithDetailsAsync(items, cancellationToken), page, total);
    }

    /// <summary>The own categories matching the <c>q</c> of the list; what an export holds (global ones are not the company's).</summary>
    internal IQueryable<Category> SearchOwn(string? q)
    {
        var own = _db.Categories.AsNoTracking();
        return SearchTerm.Parse(q) is { } term ? Named(own, term) : own;
    }

    private static IQueryable<Category> Named(IQueryable<Category> categories, string term)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return categories.Where(c => c.Name.ToLower().Contains(term));
#pragma warning restore CA1304, CA1311, CA1862
    }

    public Task<CategoryDto> CreateAsync(CategoryWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return InLockAsync(
            async () =>
            {
                var category = new Category { Name = request.Name.Trim(), ProfileCode = request.ProfileCode };
                await SetParentAsync(category, request.ParentId, cancellationToken);
                await EnsureNameFreeAsync(category, cancellationToken);
                _db.Categories.Add(category);
                return category;
            },
            cancellationToken);
    }

    public Task<CategoryDto> UpdateAsync(Guid categoryId, CategoryUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return InLockAsync(
            async () =>
            {
                var category = await FindOwnAsync(categoryId, cancellationToken);
                RowVersion.Ensure(category, request.Version);
                category.Name = request.Name.Trim();
                category.ProfileCode = request.ProfileCode;
                await SetParentAsync(category, request.ParentId, cancellationToken);
                await EnsureNameFreeAsync(category, cancellationToken);
                return category;
            },
            cancellationToken);
    }

    /// <summary>Refused while it has sub-categories or products.</summary>
    public async Task DeleteAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginLockedAsync(cancellationToken);
        var category = await FindOwnAsync(categoryId, cancellationToken);
        if (await _db.Categories.AnyAsync(c => c.ParentId == categoryId, cancellationToken))
        {
            throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "Delete or move its sub-categories first.");
        }

        if (await _db.Products.AnyAsync(p => p.CategoryId == categoryId, cancellationToken))
        {
            throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "A product uses this category. Move the product first.");
        }

        if (await _db.RawMaterials.AnyAsync(r => r.CategoryId == categoryId, cancellationToken))
        {
            throw new BusinessRuleException(CategoryProblemCodes.CategoryInUse, "A raw material uses this category. Change it there first.");
        }

        _db.Categories.Remove(category);
        await _db.SaveChangesAsync(cancellationToken);
        await CommitAsync(transaction, cancellationToken);
    }

    private async Task<CategoryDto> InLockAsync(Func<Task<Category>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginLockedAsync(cancellationToken);
        var category = await change();
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: "23503" })
        {
            // The Super Admin deleted the global parent meanwhile; the company lock does not cover that.
            throw InvalidParent();
        }

        await CommitAsync(transaction, cancellationToken);
        var row = new CategoryRow
        {
            Id = category.Id,
            Name = category.Name,
            ParentId = category.ParentId ?? category.GlobalParentId,
            ProfileCode = category.ProfileCode,
        };
        return (await WithDetailsAsync([row], cancellationToken))[0];
    }

    /// <summary>Takes the lock of the company's categories; null when the caller (an import) has the transaction already.</summary>
    private async Task<IDbContextTransaction?> BeginLockedAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var transaction = _db.Database.CurrentTransaction is null ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;
        await _db.LockCompanyCategoriesAsync(companyId, cancellationToken);
        return transaction;
    }

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

    /// <summary>The own category; a global one is read-only here, and any other id is not found.</summary>
    private async Task<Category> FindOwnAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        if (await _db.Categories.FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken) is { } category)
        {
            return category;
        }

        if (await _db.GlobalCategories.AnyAsync(c => c.Id == categoryId, cancellationToken))
        {
            throw new BusinessRuleException(CompanyCategoryProblemCodes.GlobalCategoryReadOnly, "Global categories are maintained by the platform.");
        }

        throw new NotFoundException();
    }

    /// <summary>Two levels: the parent is another top-level category, own or global, and a category with sub-categories stays top-level.</summary>
    private async Task SetParentAsync(Category category, Guid? parentId, CancellationToken cancellationToken)
    {
        category.ParentId = null;
        category.GlobalParentId = null;
        if (parentId is not { } parent)
        {
            return;
        }

        if (parent == category.Id || await _db.Categories.AnyAsync(c => c.ParentId == category.Id, cancellationToken))
        {
            throw InvalidParent();
        }

        if (await _db.Categories.AnyAsync(c => c.Id == parent && c.ParentId == null && c.GlobalParentId == null, cancellationToken))
        {
            category.ParentId = parent;
        }
        else if (await _db.GlobalCategories.AnyAsync(c => c.Id == parent && c.ParentId == null, cancellationToken))
        {
            category.GlobalParentId = parent;
        }
        else
        {
            throw InvalidParent();
        }
    }

    /// <summary>Unique under its parent without regard to case, also against the global categories at the same place (OQ-29).</summary>
    private async Task EnsureNameFreeAsync(Category category, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var name = category.Name.ToLower();
        var taken = await _db.Categories.AnyAsync(
                c => c.Id != category.Id && c.ParentId == category.ParentId && c.GlobalParentId == category.GlobalParentId && c.Name.ToLower() == name,
                cancellationToken)
            // Under an own parent there is no global category.
            || (category.ParentId == null && await _db.GlobalCategories.AnyAsync(
                c => c.ParentId == category.GlobalParentId && c.Name.ToLower() == name, cancellationToken));
#pragma warning restore CA1304, CA1311, CA1862
        if (taken)
        {
            throw new ConflictException(CategoryProblemCodes.CategoryNameTaken, "A category here already has this name.");
        }
    }

    /// <summary>Adds the names of the parents and the versions of the own rows, in one query per table.</summary>
    private async Task<List<CategoryDto>> WithDetailsAsync(IReadOnlyList<CategoryRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Where(r => !r.IsGlobal).Select(r => r.Id).ToList();
        var parentIds = rows.Where(r => r.ParentId != null).Select(r => r.ParentId!.Value).Distinct().ToList();
        var own = await _db.Categories.AsNoTracking()
            .Where(c => ids.Contains(c.Id) || parentIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        var globalNames = await _db.GlobalCategories.AsNoTracking()
            .Where(c => parentIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        return [.. rows.Select(r => new CategoryDto(r.Id, r.Name, r.IsGlobal, r.ProfileCode)
        {
            ParentId = r.ParentId,
            ParentName = r.ParentId is not { } p ? null : own.TryGetValue(p, out var parent) ? parent.Name : globalNames.GetValueOrDefault(p),
            Version = r.IsGlobal ? null : own.GetValueOrDefault(r.Id)?.Version,
        })];
    }

    private static BusinessRuleException InvalidParent() =>
        new(CategoryProblemCodes.InvalidParent, "Categories have two levels: choose another top-level category as the parent.");

    /// <summary>The columns both tables of the union have.</summary>
    private sealed class CategoryRow
    {
        public Guid Id { get; init; }

        public required string Name { get; init; }

        public Guid? ParentId { get; init; }

        public ComplianceProfileCode ProfileCode { get; init; }

        public bool IsGlobal { get; init; }
    }
}
