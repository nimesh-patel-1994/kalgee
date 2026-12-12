using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Masters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters;

/// <summary>Units of measure and their conversions (TS-013 steps 1 to 3).</summary>
public sealed class UnitService
{
    private const decimal MaxQuantity = 1_000_000_000_000m;

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public UnitService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    /// <summary>TS-013.Q5: units by code, each with its conversion to a base unit if any.</summary>
    public async Task<PageResult<UnitDto>> ListAsync(int? page, int? pageSize, string? q, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var units = Search(q);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var total = await units.LongCountAsync(cancellationToken);
        var paged = units.OrderBy(u => u.Code.ToLower()).ThenBy(u => u.Id).Skip(request.Skip).Take(request.PageSize);
#pragma warning restore CA1304, CA1311, CA1862
        var items = await WithConversionsAsync(paged, cancellationToken);
        return PageResult<UnitDto>.From(items, request, total);
    }

    /// <summary>The units matching the <c>q</c> of the list; also what an export holds.</summary>
    internal IQueryable<Unit> Search(string? q)
    {
        var units = _db.Units.AsNoTracking();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return SearchTerm.Parse(q) is { } term ? units.Where(u => u.Code.ToLower().Contains(term) || u.Name.ToLower().Contains(term)) : units;
#pragma warning restore CA1304, CA1311, CA1862
    }

    public async Task<UnitDto> CreateAsync(UnitWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var unit = new Unit { Code = request.Code, Name = request.Name.Trim(), Decimals = request.Decimals };
        await ThrowIfCodeTakenAsync(unit, cancellationToken);
        _db.Units.Add(unit);
        await SaveAsync(unit, cancellationToken);
        return await GetAsync(unit.Id, cancellationToken);
    }

    public async Task<UnitDto> UpdateAsync(Guid unitId, UnitUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var unit = await FindAsync(unitId, cancellationToken);
        RowVersion.Ensure(unit, request.Version);
        unit.Code = request.Code;
        unit.Name = request.Name.Trim();
        unit.Decimals = request.Decimals;
        await ThrowIfCodeTakenAsync(unit, cancellationToken);
        await SaveAsync(unit, cancellationToken);
        return await GetAsync(unit.Id, cancellationToken);
    }

    public async Task DeleteAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var unit = await FindAsync(unitId, cancellationToken);
        await ThrowIfInUseAsync(unitId, cancellationToken);
        _db.Units.Remove(unit);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The foreign keys of unit_conversions are the real guard against a conversion made meanwhile.
            await ThrowIfInUseAsync(unitId, cancellationToken);
            throw;
        }
    }

    /// <summary>Conversions by the code of the from-unit.</summary>
    public async Task<PageResult<UnitConversionDto>> ListConversionsAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.UnitConversions.LongCountAsync(cancellationToken);
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var items = await (
                from c in _db.UnitConversions.AsNoTracking()
                join f in _db.Units on c.FromUnitId equals f.Id
                join t in _db.Units on c.ToUnitId equals t.Id
                orderby f.Code.ToLower(), c.Id
                select new UnitConversionDto(c.Id, f.Id, f.Code, t.Id, t.Code, c.Factor))
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        return PageResult<UnitConversionDto>.From(items, request, total);
    }

    public async Task<UnitConversionDto> CreateConversionAsync(UnitConversionWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        // One at a time per company, so that two saves cannot build a chain that each check alone would refuse.
        // An import runs inside its own transaction.
        await using var transaction = _db.Database.CurrentTransaction is null ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;
        await _db.LockCompanyUnitsAsync(companyId, cancellationToken);
        var from = await FindAsync(request.FromUnitId, cancellationToken);
        var to = await FindAsync(request.ToUnitId, cancellationToken);
        if (from.Id == to.Id)
        {
            throw Invalid("A unit cannot convert to itself.");
        }

        if (await _db.UnitConversions.AnyAsync(c => c.FromUnitId == from.Id, cancellationToken))
        {
            throw new ConflictException(UnitProblemCodes.ConversionExists, "This unit already has a conversion. Delete it first.");
        }

        if (await _db.UnitConversions.AnyAsync(c => c.FromUnitId == to.Id, cancellationToken))
        {
            throw Invalid("Convert to a base unit: the chosen unit converts to another one itself.");
        }

        if (await _db.UnitConversions.AnyAsync(c => c.ToUnitId == from.Id, cancellationToken))
        {
            throw Invalid("This unit is the base of another conversion, so it cannot convert itself.");
        }

        var conversion = new UnitConversion { FromUnitId = from.Id, ToUnitId = to.Id, Factor = request.Factor };
        _db.UnitConversions.Add(conversion);
        await _db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return new UnitConversionDto(conversion.Id, from.Id, from.Code, to.Id, to.Code, conversion.Factor);
    }

    public async Task DeleteConversionAsync(Guid conversionId, CancellationToken cancellationToken)
    {
        var conversion = await _db.UnitConversions.FirstOrDefaultAsync(c => c.Id == conversionId, cancellationToken)
            ?? throw new NotFoundException();
        _db.UnitConversions.Remove(conversion);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<UnitConversionResultDto> ConvertAsync(decimal quantity, Guid fromUnitId, Guid toUnitId, CancellationToken cancellationToken)
    {
        if (quantity is < 0 or > MaxQuantity)
        {
            throw new ValidationFailedException("quantity", $"quantity must be from 0 to {MaxQuantity}.");
        }

        var from = await FindAsync(fromUnitId, cancellationToken);
        var to = await FindAsync(toUnitId, cancellationToken);
        var conversions = await _db.UnitConversions.AsNoTracking()
            .Where(c => c.FromUnitId == fromUnitId || c.FromUnitId == toUnitId)
            .ToListAsync(cancellationToken);
        var converted = UnitConverter.Convert(quantity, from.Id, to.Id, to.Decimals, conversions)
            ?? throw new BusinessRuleException(UnitProblemCodes.NoConversion, $"There is no conversion from {from.Code} to {to.Code}.");
        var path = converted.Path switch
        {
            ConversionPath.Same => UnitConversionPath.Same,
            ConversionPath.Direct => UnitConversionPath.Direct,
            ConversionPath.Inverse => UnitConversionPath.Inverse,
            _ => UnitConversionPath.ViaBase,
        };
        return new UnitConversionResultDto(quantity, from.Code, to.Code, converted.Result, converted.Rounded, path);
    }

    private static BusinessRuleException Invalid(string message) => new(UnitProblemCodes.InvalidConversion, message);

    private async Task<Unit> FindAsync(Guid unitId, CancellationToken cancellationToken) =>
        await _db.Units.FirstOrDefaultAsync(u => u.Id == unitId, cancellationToken) ?? throw new NotFoundException();

    private async Task<UnitDto> GetAsync(Guid unitId, CancellationToken cancellationToken) =>
        (await WithConversionsAsync(_db.Units.AsNoTracking().Where(u => u.Id == unitId), cancellationToken)).Single();

    /// <summary>Adds the conversions of the units read, in one further query.</summary>
    private async Task<List<UnitDto>> WithConversionsAsync(IQueryable<Unit> query, CancellationToken cancellationToken)
    {
        var units = await query.ToListAsync(cancellationToken);
        var ids = units.ConvertAll(u => u.Id);
        var conversions = await (
                from c in _db.UnitConversions.AsNoTracking()
                join t in _db.Units on c.ToUnitId equals t.Id
                where ids.Contains(c.FromUnitId)
                select new { c.FromUnitId, Conversion = new UnitBaseConversionDto(c.Id, t.Id, t.Code, c.Factor) })
            .ToDictionaryAsync(c => c.FromUnitId, c => c.Conversion, cancellationToken);
        return units.ConvertAll(u => new UnitDto(u.Id, u.Code, u.Name, u.Decimals, u.Version) { Conversion = conversions.GetValueOrDefault(u.Id) });
    }

    private async Task SaveAsync(Unit unit, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique index is the real guard against a code taken meanwhile.
            await ThrowIfCodeTakenAsync(unit, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfCodeTakenAsync(Unit unit, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var lower = unit.Code.ToLower();
        if (await _db.Units.AnyAsync(u => u.Id != unit.Id && u.Code.ToLower() == lower, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(UnitProblemCodes.UnitCodeTaken, "A unit with this code already exists.");
        }
    }

    private async Task ThrowIfInUseAsync(Guid unitId, CancellationToken cancellationToken)
    {
        if (await _db.UnitConversions.AnyAsync(c => c.FromUnitId == unitId || c.ToUnitId == unitId, cancellationToken))
        {
            throw new BusinessRuleException(UnitProblemCodes.UnitInUse, "A conversion uses this unit. Delete the conversion first.");
        }

        if (await _db.Products.AnyAsync(p => p.UnitId == unitId, cancellationToken))
        {
            throw new BusinessRuleException(UnitProblemCodes.UnitInUse, "A product uses this unit. Change it on the product first.");
        }

        if (await _db.RawMaterials.AnyAsync(r => r.UnitId == unitId, cancellationToken)
            || await _db.PackingItems.AnyAsync(p => p.UnitId == unitId, cancellationToken)
            || await _db.Labels.AnyAsync(l => l.UnitId == unitId, cancellationToken))
        {
            throw new BusinessRuleException(UnitProblemCodes.UnitInUse, "A raw material, packing item or label uses this unit.");
        }
    }
}
