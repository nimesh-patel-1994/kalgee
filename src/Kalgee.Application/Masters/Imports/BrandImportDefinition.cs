using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Domain.Importing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters.Imports;

/// <summary>Brands: the name is the record (TS-015 step 1).</summary>
public sealed class BrandImportDefinition : IImportDefinition
{
    private const string Name = "name";

    private readonly IAppDbContext _db;
    private readonly BrandService _brands;
    private readonly IValidator<BrandWriteRequest> _validator;

    public BrandImportDefinition(IAppDbContext db, BrandService brands, IValidator<BrandWriteRequest> validator)
    {
        _db = db;
        _brands = brands;
        _validator = validator;
    }

    public static IReadOnlyList<ImportColumn> ColumnList { get; } = [new(Name, true, "Brand name, up to 80 characters")];

    public ImportEntity Entity => ImportEntity.Brands;

    public IReadOnlyList<ImportColumn> Columns => ColumnList;

    public IReadOnlyList<IReadOnlyList<string>> Examples { get; } = [["Sample Foods"], ["Sample Home"]];

    public string? NaturalKey(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(Name) is { } name ? ImportDefinitionExtensions.Key(name) : null;
    }

    public string? ColumnOf(string problemCode) => problemCode == BrandProblemCodes.BrandNameTaken ? Name : null;

    public async Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        var request = new BrandWriteRequest { Name = values.Text(Name)! };
        _validator.Validate(request, ImportDefinitionExtensions.CamelCase);
        var key = ImportDefinitionExtensions.Key(request.Name);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var existing = await _db.Brands.AsNoTracking().FirstOrDefaultAsync(b => b.Name.ToLower() == key, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        if (existing is null)
        {
            return new ImportOutcome(ImportRowAction.Create, (await _brands.CreateAsync(request, cancellationToken)).Id);
        }

        if (existing.Name == request.Name)
        {
            return new ImportOutcome(ImportRowAction.Unchanged, existing.Id);
        }

        await _brands.UpdateAsync(existing.Id, new BrandUpdateRequest { Name = request.Name, Version = existing.Version }, cancellationToken);
        return new ImportOutcome(ImportRowAction.Update, existing.Id);
    }

    public Task<long> CountAsync(string? q, CancellationToken cancellationToken) => _brands.Search(q).LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var names = await _brands.Search(q).OrderBy(b => b.Name.ToLower()).ThenBy(b => b.Id).Select(b => b.Name).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        return [.. names.Select(n => (IReadOnlyList<string?>)[n])];
    }
}
