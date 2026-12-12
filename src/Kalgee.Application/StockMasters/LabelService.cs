using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Files;
using Kalgee.Domain.Files;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.StockMasters;

/// <summary>The labels of a company's products (TS-018 steps 3 and 8).</summary>
public sealed class LabelService
{
    private readonly IAppDbContext _db;

    public LabelService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PageResult<LabelDto>> ListAsync(int? page, int? pageSize, string? q, Guid? productId, bool? active, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var rows = _db.Labels.AsNoTracking();
        if (productId is { } product)
        {
            rows = rows.Where(l => l.ProductId == product);
        }

        if (active is { } wanted)
        {
            rows = rows.Where(l => l.Active == wanted);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(q) is { } term)
        {
            rows = rows.Where(l => l.Name.ToLower().Contains(term));
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var found = await rows.OrderBy(l => l.Name.ToLower()).ThenBy(l => l.Id).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<LabelDto>.From(await ToDtosAsync(found, cancellationToken), request, total);
    }

    public async Task<LabelDto> CreateAsync(LabelWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureReferencesAsync(request, cancellationToken);
        var label = new Label { Name = string.Empty, Size = string.Empty, Language = string.Empty };
        Apply(label, request);
        await ThrowIfTakenAsync(label, cancellationToken);
        _db.Labels.Add(label);
        MasterStock.Add(_db, StockItemType.Label, label.Id, label.UnitId);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(label, cancellationToken), cancellationToken);
        return (await ToDtosAsync([label], cancellationToken))[0];
    }

    public async Task<LabelDto> UpdateAsync(Guid labelId, LabelUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var label = await _db.Labels.FirstOrDefaultAsync(l => l.Id == labelId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(label, request.Version);
        await EnsureReferencesAsync(request, cancellationToken);
        await MasterStock.ChangeUnitAsync(_db, StockItemType.Label, label.Id, request.UnitId, cancellationToken);
        Apply(label, request);
        await ThrowIfTakenAsync(label, cancellationToken);
        await MasterStock.SaveAsync(_db, () => ThrowIfTakenAsync(label, cancellationToken), cancellationToken);
        return (await ToDtosAsync([label], cancellationToken))[0];
    }

    private static void Apply(Label label, LabelWriteRequest request)
    {
        label.Name = request.Name.Trim();
        label.ProductId = request.ProductId;
        label.Size = request.Size.Trim();
        label.Language = request.Language.Trim();
        label.UnitId = request.UnitId;
        label.Price = request.Price;
        label.DesignFileId = request.DesignFileId;
        label.Active = request.Active;
    }

    /// <summary>The product, unit and design file are the company's own; the file was uploaded as a label design (SEC-BE-021).</summary>
    private async Task EnsureReferencesAsync(LabelWriteRequest request, CancellationToken cancellationToken)
    {
        await MasterStock.EnsureUnitAsync(_db, request.UnitId, cancellationToken);
        if (!await _db.Products.AnyAsync(p => p.Id == request.ProductId, cancellationToken)
            || (request.DesignFileId is { } fileId && !await _db.Files.AnyAsync(f => f.Id == fileId && f.Purpose == StoredFile.PurposeLabelDesign, cancellationToken)))
        {
            throw new NotFoundException();
        }
    }

    private async Task ThrowIfTakenAsync(Label label, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var size = label.Size.ToLower();
        var language = label.Language.ToLower();
        if (await _db.Labels.AnyAsync(
            l => l.Id != label.Id && l.ProductId == label.ProductId && l.Size.ToLower() == size && l.Language.ToLower() == language, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(StockMasterProblemCodes.LabelExists, "This product already has a label of this size and language.");
        }
    }

    private async Task<List<LabelDto>> ToDtosAsync(IReadOnlyList<Label> rows, CancellationToken cancellationToken)
    {
        var stock = await MasterStock.ReadAsync(_db, StockItemType.Label, [.. rows.Select(l => l.Id)], cancellationToken);
        var units = await MasterStock.UnitCodesAsync(_db, [.. rows.Select(l => l.UnitId)], cancellationToken);
        var productIds = rows.Select(l => l.ProductId).ToList();
        var products = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var fileIds = rows.Where(l => l.DesignFileId != null).Select(l => l.DesignFileId!.Value).ToList();
        var files = await _db.Files.AsNoTracking().Where(f => fileIds.Contains(f.Id)).ToDictionaryAsync(
            f => f.Id, f => new FileRefDto(f.Id, f.Purpose, f.ContentType, f.SizeBytes) { OriginalName = f.OriginalName }, cancellationToken);
        return [.. rows.Select(l => new LabelDto(
            l.Id, l.Name, l.ProductId, l.Size, l.Language, l.UnitId, l.Active, products[l.ProductId], units[l.UnitId], stock[l.Id].StockItemId,
            stock[l.Id].OnHandQty, stock[l.Id].UnitLocked, l.Version)
        {
            Price = l.Price,
            DesignFileId = l.DesignFileId,
            DesignFile = l.DesignFileId is { } id ? files.GetValueOrDefault(id) : null,
        })];
    }
}
