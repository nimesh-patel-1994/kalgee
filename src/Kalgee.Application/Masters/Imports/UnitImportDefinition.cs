using System.Globalization;

using FluentValidation;

using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Domain.Access;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Masters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters.Imports;

/// <summary>
/// Units and their conversion, by code (TS-015 step 1). Rows without a conversion are applied first, so that a unit may be defined
/// anywhere in the file; the rules of a conversion are those of <see cref="UnitService"/>.
/// </summary>
public sealed class UnitImportDefinition : IImportDefinition
{
    private const string Code = "code";
    private const string Name = "name";
    private const string Decimals = "decimals";
    private const string ConvertsTo = "convertsTo";
    private const string Factor = "factor";

    private readonly IAppDbContext _db;
    private readonly UnitService _units;
    private readonly IValidator<UnitWriteRequest> _validator;
    private readonly IValidator<UnitConversionWriteRequest> _conversionValidator;
    private readonly PermissionService _permissions;
    private readonly ICurrentUser _currentUser;

    public UnitImportDefinition(
        IAppDbContext db,
        UnitService units,
        IValidator<UnitWriteRequest> validator,
        IValidator<UnitConversionWriteRequest> conversionValidator,
        PermissionService permissions,
        ICurrentUser currentUser)
    {
        _db = db;
        _units = units;
        _validator = validator;
        _conversionValidator = conversionValidator;
        _permissions = permissions;
        _currentUser = currentUser;
    }

    public static IReadOnlyList<ImportColumn> ColumnList { get; } =
    [
        new(Code, true, "Short code: letters, digits, dots, dashes or underscores, up to 10"),
        new(Name, true, "Unit name, up to 50 characters"),
        new(Decimals, true, "Decimals of a quantity, 0 to 3"),
        new(ConvertsTo, false, "Code of the base unit, saved or in this file; with factor"),
        new(Factor, false, "1 of this unit = factor of the base unit; with convertsTo"),
    ];

    public ImportEntity Entity => ImportEntity.Units;

    public IReadOnlyList<ImportColumn> Columns => ColumnList;

    public IReadOnlyList<IReadOnlyList<string>> Examples { get; } =
    [
        ["kg", "Kilogram", "3", "", ""],
        ["g", "Gram", "0", "kg", "0.001"],
        ["l", "Litre", "3", "", ""],
        ["ml", "Millilitre", "0", "l", "0.001"],
        ["pcs", "Pieces", "0", "", ""],
        ["box", "Box", "0", "pcs", "12"],
    ];

    public string? NaturalKey(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(Code) is { } code ? ImportDefinitionExtensions.Key(code) : null;
    }

    public IReadOnlyList<string> References(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(ConvertsTo) is { } target ? [ImportDefinitionExtensions.Key(target)] : [];
    }

    public int Pass(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(ConvertsTo) is null ? 0 : 1;
    }

    public string? ColumnOf(string problemCode) => problemCode switch
    {
        UnitProblemCodes.UnitCodeTaken => Code,
        UnitProblemCodes.InvalidConversion or UnitProblemCodes.ConversionExists => ConvertsTo,
        _ => null,
    };

    public async Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (!int.TryParse(values.Text(Decimals), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var decimals))
        {
            throw new ImportRowException(Decimals, ImportProblemCodes.InvalidValue, "decimals is a whole number from 0 to 3.");
        }

        var request = new UnitWriteRequest { Code = values.Text(Code)!, Name = values.Text(Name)!, Decimals = decimals };
        _validator.Validate(request, ImportDefinitionExtensions.CamelCase);
        var targetCode = values.Text(ConvertsTo);
        var factor = ParseFactor(values, targetCode);
        var existing = await FindAsync(request.Code, cancellationToken);
        var target = targetCode is null ? null : await TargetAsync(request.Code, targetCode, cancellationToken);
        var conversion = existing is null
            ? null
            : await _db.UnitConversions.AsNoTracking().FirstOrDefaultAsync(c => c.FromUnitId == existing.Id, cancellationToken);

        // Without the column the conversion stays as it is.
        var conversionChanges = values.Has(ConvertsTo)
            && (target is null ? conversion is not null : conversion is null || conversion.ToUnitId != target.Id || conversion.Factor != factor);
        if (target is not null)
        {
            _conversionValidator.Validate(
                new UnitConversionWriteRequest { FromUnitId = existing?.Id ?? Guid.CreateVersion7(), ToUnitId = target.Id, Factor = factor!.Value },
                ImportDefinitionExtensions.CamelCase);
        }

        // A change of a saved conversion deletes it, which needs its own right (SEC-BE-018).
        if (conversionChanges && conversion is not null && !await MayDeleteAsync(cancellationToken))
        {
            throw new ImportRowException(ConvertsTo, "forbidden", "Changing or removing a saved conversion needs the right to delete units.");
        }

        var unitChanges = existing is null || existing.Code != request.Code || existing.Name != request.Name || existing.Decimals != request.Decimals;
        var id = existing?.Id ?? (await _units.CreateAsync(request, cancellationToken)).Id;
        if (existing is not null && unitChanges)
        {
            await _units.UpdateAsync(
                id, new UnitUpdateRequest { Code = request.Code, Name = request.Name, Decimals = request.Decimals, Version = existing.Version }, cancellationToken);
        }

        if (conversionChanges)
        {
            if (conversion is not null)
            {
                await _units.DeleteConversionAsync(conversion.Id, cancellationToken);
            }

            if (target is not null)
            {
                await _units.CreateConversionAsync(
                    new UnitConversionWriteRequest { FromUnitId = id, ToUnitId = target.Id, Factor = factor!.Value }, cancellationToken);
            }
        }

        var action = existing is null ? ImportRowAction.Create
            : unitChanges || conversionChanges ? ImportRowAction.Update
            : ImportRowAction.Unchanged;
        return new ImportOutcome(action, id);
    }

    public Task<long> CountAsync(string? q, CancellationToken cancellationToken) => _units.Search(q).LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var units = await _units.Search(q).OrderBy(u => u.Code.ToLower()).ThenBy(u => u.Id).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        var conversions = await (
                from c in _db.UnitConversions.AsNoTracking()
                join t in _db.Units on c.ToUnitId equals t.Id
                select new { c.FromUnitId, t.Code, c.Factor })
            .ToDictionaryAsync(c => c.FromUnitId, cancellationToken);
        return [.. units.Select(u =>
        {
            var conversion = conversions.GetValueOrDefault(u.Id);
            return (IReadOnlyList<string?>)
            [
                u.Code, u.Name, u.Decimals.ToString(CultureInfo.InvariantCulture), conversion?.Code,
                conversion?.Factor.ToString("0.######", CultureInfo.InvariantCulture),
            ];
        })];
    }

    private async Task<bool> MayDeleteAsync(CancellationToken cancellationToken) =>
        _currentUser.UserId is { } userId
        && (await _permissions.GetEffectiveAsync(userId, cancellationToken)).Permissions.Contains(ImportDefinitionRegistry.NameOf(Entity), PermissionAction.Delete);

    private static decimal? ParseFactor(ImportValues values, string? targetCode)
    {
        var text = values.Text(Factor);
        if ((targetCode is null) != (text is null))
        {
            throw new ImportRowException(targetCode is null ? ConvertsTo : Factor, ImportProblemCodes.InvalidValue, "Give both convertsTo and factor, or neither.");
        }

        if (text is null)
        {
            return null;
        }

        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var factor)
            ? factor
            : throw new ImportRowException(Factor, ImportProblemCodes.InvalidValue, "factor is a number.");
    }

    private async Task<Unit> TargetAsync(string code, string targetCode, CancellationToken cancellationToken)
    {
        if (ImportDefinitionExtensions.Key(code) == ImportDefinitionExtensions.Key(targetCode))
        {
            throw new ImportRowException(ConvertsTo, UnitProblemCodes.InvalidConversion, "A unit cannot convert to itself.");
        }

        return await FindAsync(targetCode, cancellationToken)
            ?? throw new ImportRowException(ConvertsTo, ImportProblemCodes.UnknownUnit, "No saved unit and no valid row of the file has this code.");
    }

    private Task<Unit?> FindAsync(string code, CancellationToken cancellationToken)
    {
        var key = ImportDefinitionExtensions.Key(code);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return _db.Units.AsNoTracking().FirstOrDefaultAsync(u => u.Code.ToLower() == key, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
    }
}
