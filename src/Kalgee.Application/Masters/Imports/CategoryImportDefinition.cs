using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Application.Platform;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters.Imports;

/// <summary>
/// Own categories by parent name and name (TS-015 step 1). A parent is an own top-level category, saved or earlier in the file, or
/// a global top-level one; global categories are never written or exported.
/// </summary>
public sealed class CategoryImportDefinition : IImportDefinition
{
    private const string Name = "name";
    private const string Parent = "parent";
    private const string Profile = "profile";

    private readonly IAppDbContext _db;
    private readonly CategoryService _categories;
    private readonly IValidator<CategoryWriteRequest> _validator;

    public CategoryImportDefinition(IAppDbContext db, CategoryService categories, IValidator<CategoryWriteRequest> validator)
    {
        _db = db;
        _categories = categories;
        _validator = validator;
    }

    public static IReadOnlyList<ImportColumn> ColumnList { get; } =
    [
        new(Name, true, "Category name, up to 80 characters"),
        new(Parent, false, "Name of a top-level category (yours or a global one); empty for a top-level row"),
        new(Profile, false, "food, packaged or other; required for a new top-level category, otherwise the parent's"),
    ];

    public ImportEntity Entity => ImportEntity.Categories;

    public IReadOnlyList<ImportColumn> Columns => ColumnList;

    public IReadOnlyList<IReadOnlyList<string>> Examples { get; } =
        [["Sample Snacks", "", "food"], ["Sample Biscuits", "Sample Snacks", ""], ["Sample Tools", "", "other"]];

    public string? NaturalKey(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(Name) is { } name ? KeyOf(values.Text(Parent), name) : null;
    }

    public IReadOnlyList<string> References(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(Parent) is { } parent ? [KeyOf(null, parent)] : [];
    }

    public string? ColumnOf(string problemCode) => problemCode switch
    {
        CategoryProblemCodes.CategoryNameTaken => Name,
        CategoryProblemCodes.InvalidParent => Parent,
        _ => null,
    };

    public async Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        var name = values.Text(Name)!;
        var parent = values.Text(Parent) is { } parentName ? await FindParentAsync(parentName, cancellationToken) : null;
        var key = ImportDefinitionExtensions.Key(name);
        Guid? ownParent = parent is { IsGlobal: false } ? parent.Id : null;
        Guid? globalParent = parent is { IsGlobal: true } ? parent.Id : null;
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var existing = await _db.Categories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ParentId == ownParent && c.GlobalParentId == globalParent && c.Name.ToLower() == key, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        var profile = ParseProfile(values.Text(Profile)) ?? existing?.ProfileCode ?? parent?.Profile
            ?? throw new ImportRowException(Profile, ImportProblemCodes.Required, "profile is required for a top-level category.");
        var request = new CategoryWriteRequest { Name = name, ParentId = parent?.Id, ProfileCode = profile };
        _validator.Validate(request, ImportDefinitionExtensions.CamelCase);

        if (existing is null)
        {
            return new ImportOutcome(ImportRowAction.Create, (await _categories.CreateAsync(request, cancellationToken)).Id);
        }

        if (existing.Name == name && existing.ProfileCode == profile)
        {
            return new ImportOutcome(ImportRowAction.Unchanged, existing.Id);
        }

        await _categories.UpdateAsync(
            existing.Id, new CategoryUpdateRequest { Name = name, ParentId = parent?.Id, ProfileCode = profile, Version = existing.Version }, cancellationToken);
        return new ImportOutcome(ImportRowAction.Update, existing.Id);
    }

    public Task<long> CountAsync(string? q, CancellationToken cancellationToken) => _categories.SearchOwn(q).LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken)
    {
        // Top-level rows first: a parent has to come before its sub-categories when the file is imported again.
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var own = await _categories.SearchOwn(q)
            .OrderBy(c => c.ParentId != null).ThenBy(c => c.Name.ToLower()).ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        var parentIds = own.Where(c => c.ParentId != null).Select(c => c.ParentId!.Value).Distinct().ToList();
        var globalIds = own.Where(c => c.GlobalParentId != null).Select(c => c.GlobalParentId!.Value).Distinct().ToList();
        var parents = await _db.Categories.AsNoTracking().Where(c => parentIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var globals = await _db.GlobalCategories.AsNoTracking().Where(c => globalIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        return [.. own.Select(c => (IReadOnlyList<string?>)
        [
            c.Name,
            c.ParentId is { } p ? parents.GetValueOrDefault(p) : c.GlobalParentId is { } g ? globals.GetValueOrDefault(g) : null,
            ImportDefinitionExtensions.Key(c.ProfileCode.ToString()),
        ])];
    }

    private static string KeyOf(string? parent, string name) => ImportDefinitionExtensions.Key(parent) + "\n" + ImportDefinitionExtensions.Key(name);

    private static ComplianceProfileCode? ParseProfile(string? text) => text is null ? null
        : Enum.GetValues<ComplianceProfileCode>().Cast<ComplianceProfileCode?>()
            .FirstOrDefault(p => string.Equals(p.ToString(), text, StringComparison.OrdinalIgnoreCase))
            ?? throw new ImportRowException(Profile, ImportProblemCodes.InvalidValue, "profile is food, packaged or other.");

    /// <summary>An own top-level category by name (those of earlier rows are there already), else a global one.</summary>
    private async Task<ParentCategory> FindParentAsync(string name, CancellationToken cancellationToken)
    {
        var key = ImportDefinitionExtensions.Key(name);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var own = await _db.Categories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ParentId == null && c.GlobalParentId == null && c.Name.ToLower() == key, cancellationToken);
        if (own is not null)
        {
            return new ParentCategory(own.Id, own.ProfileCode, false);
        }

        var global = await _db.GlobalCategories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ParentId == null && c.Name.ToLower() == key, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return global is not null
            ? new ParentCategory(global.Id, global.ProfileCode, true)
            : throw new ImportRowException(Parent, CategoryProblemCodes.InvalidParent, "No top-level category, saved or earlier in the file, has this name.");
    }

    private sealed record ParentCategory(Guid Id, ComplianceProfileCode Profile, bool IsGlobal);
}
