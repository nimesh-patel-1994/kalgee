using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.StockMasters;

/// <summary>The packing items of a company (TS-018 steps 2 and 8).</summary>
public sealed class PackingItemService
{
    private readonly IAppDbContext _db;

    public PackingItemService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PageResult<PackingItemDto>> ListAsync(int? page, int? pageSize, string? q, string? kind, bool? active, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var wantedKind = ContractEnums.Parse<PackingKind>(kind, "kind");
        var rows = _db.PackingItems.AsNoTracking();
        if (wantedKind is { } k)
        {
            rows = rows.Where(p => p.Kind == k);
        }

        if (active is { } wanted)
        {
            rows = rows.Where(p => p.Active == wanted);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(q) is { } term)
        {
            rows = rows.Where(p => p.Name.ToLower().Contains(term));
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var found = await rows.OrderBy(p => p.Name.ToLower()).ThenBy(p => p.Id).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<PackingItemDto>.From(await ToDtosAsync(found, cancellationToken), request, total);
    }

    public async Task<PackingItemDto> CreateAsync(PackingItemWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await MasterStock.EnsureUnitAsync(_db, request.UnitId, cancellationToken);
        var packing = new PackingItem { Name = string.Empty };
        Apply(packing, request);
        await ThrowIfTakenAsync(packing, cancellationToken);
        _db.PackingItems.Add(packing);
        MasterStock.Add(_db, StockItemType.Packing, packing.Id, packing.UnitId);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(packing, cancellationToken), cancellationToken);
        return (await ToDtosAsync([packing], cancellationToken))[0];
    }

    public async Task<PackingItemDto> UpdateAsync(Guid packingItemId, PackingItemUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var packing = await _db.PackingItems.FirstOrDefaultAsync(p => p.Id == packingItemId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(packing, request.Version);
        await MasterStock.EnsureUnitAsync(_db, request.UnitId, cancellationToken);
        await MasterStock.ChangeUnitAsync(_db, StockItemType.Packing, packing.Id, request.UnitId, cancellationToken);
        Apply(packing, request);
        await ThrowIfTakenAsync(packing, cancellationToken);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(packing, cancellationToken), cancellationToken);
        return (await ToDtosAsync([packing], cancellationToken))[0];
    }

    private static void Apply(PackingItem packing, PackingItemWriteRequest request)
    {
        packing.Name = request.Name.Trim();
        packing.Kind = request.Kind;
        packing.UnitId = request.UnitId;
        packing.Price = request.Price;
        packing.Active = request.Active;
    }

    private async Task ThrowIfTakenAsync(PackingItem packing, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var name = packing.Name.ToLower();
        if (await _db.PackingItems.AnyAsync(p => p.Id != packing.Id && p.Name.ToLower() == name, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(StockMasterProblemCodes.NameTaken, "A packing item with this name already exists.");
        }
    }

    private async Task<List<PackingItemDto>> ToDtosAsync(IReadOnlyList<PackingItem> rows, CancellationToken cancellationToken)
    {
        var stock = await MasterStock.ReadAsync(_db, StockItemType.Packing, [.. rows.Select(p => p.Id)], cancellationToken);
        var units = await MasterStock.UnitCodesAsync(_db, [.. rows.Select(p => p.UnitId)], cancellationToken);
        return [.. rows.Select(p => new PackingItemDto(
            p.Id, p.Name, p.Kind, p.UnitId, p.Active, units[p.UnitId], stock[p.Id].StockItemId, stock[p.Id].OnHandQty, stock[p.Id].UnitLocked, p.Version)
        {
            Price = p.Price,
        })];
    }
}
