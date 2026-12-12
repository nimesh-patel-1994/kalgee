using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.StockMasters;

/// <summary>The raw materials of a company (TS-018 steps 1 and 8). No delete in PH-1: they are made inactive.</summary>
public sealed class RawMaterialService
{
    private readonly IAppDbContext _db;

    public RawMaterialService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PageResult<RawMaterialDto>> ListAsync(int? page, int? pageSize, string? q, bool? active, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var rows = _db.RawMaterials.AsNoTracking();
        if (active is { } wanted)
        {
            rows = rows.Where(r => r.Active == wanted);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(q) is { } term)
        {
            rows = rows.Where(r => r.Name.ToLower().Contains(term) || r.Code.ToLower().Contains(term));
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var found = await rows.OrderBy(r => r.Code.ToLower()).ThenBy(r => r.Id).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<RawMaterialDto>.From(await ToDtosAsync(found, cancellationToken), request, total);
    }

    public async Task<RawMaterialDto> CreateAsync(RawMaterialWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureReferencesAsync(request, null, cancellationToken);
        var material = new RawMaterial { Code = request.Code, Name = string.Empty };
        Apply(material, request);
        await ThrowIfTakenAsync(material, cancellationToken);
        _db.RawMaterials.Add(material);
        MasterStock.Add(_db, StockItemType.RawMaterial, material.Id, material.UnitId);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(material, cancellationToken), cancellationToken);
        return (await ToDtosAsync([material], cancellationToken))[0];
    }

    public async Task<RawMaterialDto> UpdateAsync(Guid rawMaterialId, RawMaterialUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var material = await _db.RawMaterials.FirstOrDefaultAsync(r => r.Id == rawMaterialId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(material, request.Version);
        await EnsureReferencesAsync(request, material.DefaultSupplierId, cancellationToken);
        await MasterStock.ChangeUnitAsync(_db, StockItemType.RawMaterial, material.Id, request.UnitId, cancellationToken);
        Apply(material, request);
        await ThrowIfTakenAsync(material, cancellationToken);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(material, cancellationToken), cancellationToken);
        return (await ToDtosAsync([material], cancellationToken))[0];
    }

    private static void Apply(RawMaterial material, RawMaterialWriteRequest request)
    {
        material.Code = request.Code;
        material.Name = request.Name.Trim();
        material.UnitId = request.UnitId;
        material.CategoryId = request.CategoryId;
        material.DefaultSupplierId = request.DefaultSupplierId;
        material.StandardPrice = request.StandardPrice;
        material.Active = request.Active;
    }

    /// <summary>The unit, category and supplier are the company's own; a supplier newly chosen must be active.</summary>
    private async Task EnsureReferencesAsync(RawMaterialWriteRequest request, Guid? currentSupplierId, CancellationToken cancellationToken)
    {
        await MasterStock.EnsureUnitAsync(_db, request.UnitId, cancellationToken);
        if ((request.CategoryId is { } categoryId && !await _db.Categories.AnyAsync(c => c.Id == categoryId, cancellationToken))
            || (request.DefaultSupplierId is { } supplierId
                && !await _db.Suppliers.AnyAsync(s => s.Id == supplierId && (s.Active || s.Id == currentSupplierId), cancellationToken)))
        {
            throw new NotFoundException();
        }
    }

    private async Task ThrowIfTakenAsync(RawMaterial material, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var code = material.Code.ToLower();
        if (await _db.RawMaterials.AnyAsync(r => r.Id != material.Id && r.Code.ToLower() == code, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(StockMasterProblemCodes.CodeTaken, "A raw material with this code already exists.");
        }
    }

    private async Task<List<RawMaterialDto>> ToDtosAsync(IReadOnlyList<RawMaterial> rows, CancellationToken cancellationToken)
    {
        var stock = await MasterStock.ReadAsync(_db, StockItemType.RawMaterial, [.. rows.Select(r => r.Id)], cancellationToken);
        var units = await MasterStock.UnitCodesAsync(_db, [.. rows.Select(r => r.UnitId)], cancellationToken);
        var categoryIds = rows.Where(r => r.CategoryId != null).Select(r => r.CategoryId!.Value).ToList();
        var categories = await _db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var supplierIds = rows.Where(r => r.DefaultSupplierId != null).Select(r => r.DefaultSupplierId!.Value).ToList();
        var suppliers = await _db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return [.. rows.Select(r => new RawMaterialDto(
            r.Id, r.Code, r.Name, r.UnitId, r.Active, units[r.UnitId], stock[r.Id].StockItemId, stock[r.Id].OnHandQty, stock[r.Id].UnitLocked, r.Version)
        {
            CategoryId = r.CategoryId,
            CategoryName = r.CategoryId is { } c ? categories.GetValueOrDefault(c) : null,
            DefaultSupplierId = r.DefaultSupplierId,
            DefaultSupplierName = r.DefaultSupplierId is { } s ? suppliers.GetValueOrDefault(s) : null,
            StandardPrice = r.StandardPrice,
        })];
    }
}
