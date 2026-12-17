using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>TS-030.Q1: the products a bill may hold, with their sellable stock (REQ-041, OQ-85).</summary>
public sealed class SellableProductQueryService
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 25;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public SellableProductQueryService(IAppDbContext db, RequestContext request, IClock clock)
    {
        _db = db;
        _request = request;
        _clock = clock;
    }

    /// <summary>The batches of one product a bill may pin: available, not expired, in the order FEFO takes them; no cost.</summary>
    public async Task<PageResult<SellableBatchDto>> ListBatchesAsync(Guid stockItemId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var item = await _db.StockItems.AsNoTracking()
                .Where(i => i.Id == stockItemId && i.ItemType == StockItemType.FinishedGood && _db.Products.Any(p => p.Id == i.RefId && p.Active))
                .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException();
        var today = await CompanyCalendar.TodayAsync(_db, companyId, _clock.UtcNow, cancellationToken);
        var batches = (await StockPostingService.AvailableHoldingsAsync(_db, item, tracked: false, cancellationToken))
            .Cast<StockBatch>()
            .Where(b => !FefoAllocator.IsExpired(b.ExpiryDate, today))
            .OrderBy(b => b.ToFefo(), FefoAllocator.Order)
            .ToList();
        return PageResult<SellableBatchDto>.From([.. batches.Skip(request.Skip).Take(request.PageSize).Select(Batch)], request, batches.Count);
    }

    private static SellableBatchDto Batch(StockBatch b) => new(b.Id, b.Number, b.ExpiryDate!.Value, b.QtyOnHand, b.SellingPrice, b.Mrp);

    public async Task<PageResult<SellableProductDto>> ListAsync(SellableProductQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.PageSize > MaxPageSize)
        {
            throw new ValidationFailedException("pageSize", $"pageSize must be between 1 and {MaxPageSize}.");
        }

        var page = PageRequest.Create(query.Page, query.PageSize ?? DefaultPageSize);
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var rows = from p in _db.Products.AsNoTracking().Where(p => p.Active)
                   join i in _db.StockItems.AsNoTracking().Where(i => i.ItemType == StockItemType.FinishedGood) on p.Id equals i.RefId
                   select new { Product = p, Item = i };
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(query.Q) is { } term)
        {
            var barcode = query.Q!.Trim();
            rows = rows.Where(r => r.Product.Name.ToLower().Contains(term) || r.Product.Sku.ToLower().Contains(term) || r.Product.Barcode == barcode);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var found = await rows.OrderBy(r => r.Product.Name.ToLower()).ThenBy(r => r.Product.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862

        // One read of the batches of the whole page; the expired ones are left out.
        var today = await CompanyCalendar.TodayAsync(_db, companyId, _clock.UtcNow, cancellationToken);
        var itemIds = found.Select(r => r.Item.Id).ToList();
        var batches = (await _db.StockBatches.AsNoTracking()
                .Where(b => itemIds.Contains(b.StockItemId) && b.QtyOnHand > 0 && b.Status == HoldingStatus.Available
                    && (b.ExpiryDate == null || b.ExpiryDate >= today))
                .ToListAsync(cancellationToken))
            .ToLookup(b => b.StockItemId);
        var infos = await StockItemNames.ReadAsync(_db, [.. found.Select(r => r.Item)], cancellationToken);

        return PageResult<SellableProductDto>.From(
            [.. found.Select(r =>
            {
                var held = batches[r.Item.Id].OrderBy(b => b.ToFefo(), FefoAllocator.Order).ToList();
                var first = held.FirstOrDefault();
                var info = infos[r.Item.Id];
                var p = r.Product;
                return new SellableProductDto(
                    p.Id, r.Item.Id, p.Name, info.UnitCode, info.UnitDecimals, p.HsnCode, p.IgstRate, p.TaxType, p.SellingPrice, p.Mrp,
                    held.Sum(b => b.QtyOnHand))
                {
                    Sku = p.Sku,
                    Barcode = p.Barcode,
                    WholesalePrice = p.WholesalePrice,
                    FirstBatch = first is null ? null : Batch(first),
                };
            })],
            page,
            total);
    }
}
