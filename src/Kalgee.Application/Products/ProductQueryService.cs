using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Files;
using Kalgee.Application.Tax;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Products;

/// <summary>Reads of products (TS-016 steps 11 and the defaults of the form). Writes are <see cref="ProductService"/>'s.</summary>
public sealed class ProductQueryService
{
    /// <summary>The properties of <c>ProductSummary</c> a client may ask for with <c>fields</c>; <c>id</c> is always there.</summary>
    private static readonly Dictionary<string, Func<ProductSummaryDto, object?>> SummaryFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = p => p.Name,
        ["sku"] = p => p.Sku,
        ["barcode"] = p => p.Barcode,
        ["categoryName"] = p => p.CategoryName,
        ["unitCode"] = p => p.UnitCode,
        ["mrp"] = p => p.Mrp,
        ["sellingPrice"] = p => p.SellingPrice,
        ["hsnCode"] = p => p.HsnCode,
        ["taxOnDefault"] = p => p.TaxOnDefault,
        ["rates"] = p => p.Rates,
        ["onHandQty"] = p => p.OnHandQty,
        ["active"] = p => p.Active,
        ["visibleOnWebsite"] = p => p.VisibleOnWebsite,
        ["mainImageFileId"] = p => p.MainImageFileId,
        ["stockItemId"] = p => p.StockItemId,
        ["updatedAt"] = p => p.UpdatedAt,
        ["version"] = p => p.Version,
    };

    private readonly IAppDbContext _db;

    public ProductQueryService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>What the product form needs, for anyone who may view products (the tax default itself is for the Company Admin).</summary>
    public async Task<ProductDefaultsDto> GetDefaultsAsync(CancellationToken cancellationToken)
    {
        var defaults = await _db.CompanyTaxDefaults.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var licence = await _db.CompanySettings.AsNoTracking()
            .AnyAsync(s => s.FssaiLicenceNumber != null && s.FssaiLicenceNumber != string.Empty, cancellationToken);
        return new ProductDefaultsDto(defaults is not null, defaults?.PricesIncludeTax ?? false, licence, ProductImage.MaxImages, FileService.MaxImageBytes)
        {
            DefaultRates = defaults is null ? null : new GstRatesDto(defaults.CgstRate, defaults.SgstRate, defaults.IgstRate),
        };
    }

    /// <summary>TS-016.Q1: by name, with the stock on hand and the main image. The result items are summaries, or dictionaries of <c>fields</c>.</summary>
    public async Task<PageResult<object>> ListAsync(ProductQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var fields = ParseFields(query.Fields);
        var products = Filter(_db.Products.AsNoTracking(), query);
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var ordered = (query.Sort?.Trim() ?? "name") switch
        {
            "name" => products.OrderBy(p => p.Name.ToLower()).ThenBy(p => p.Id),
            "-name" => products.OrderByDescending(p => p.Name.ToLower()).ThenBy(p => p.Id),
            "sku" => products.OrderBy(p => p.Sku.ToLower()).ThenBy(p => p.Id),
            "-updatedAt" => products.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Id),
            _ => throw new ValidationFailedException("sort", "sort must be one of: name, -name, sku, -updatedAt."),
        };
#pragma warning restore CA1304, CA1311
        var total = await products.LongCountAsync(cancellationToken);
        var rows = await ordered.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        var items = await SummariesAsync(rows, cancellationToken);
        IReadOnlyList<object> result = fields is null ? [.. items] : [.. items.Select(item => Pick(item, fields))];
        return PageResult<object>.From(result, page, total);
    }

    public async Task<ProductDto> GetAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, cancellationToken) ?? throw new NotFoundException();
        var unit = await _db.Units.AsNoTracking().FirstAsync(u => u.Id == product.UnitId, cancellationToken);
        var stock = await _db.StockItems.AsNoTracking().FirstAsync(s => s.ItemType == StockItemType.FinishedGood && s.RefId == productId, cancellationToken);
        var category = await CategoryOfAsync(product, cancellationToken);
        var brandName = product.BrandId is { } brandId
            ? await _db.Brands.AsNoTracking().Where(b => b.Id == brandId).Select(b => b.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var values = await _db.ProductCompliances.AsNoTracking().Where(c => c.Id == productId).Select(c => c.Values).FirstOrDefaultAsync(cancellationToken);
        var images = await (
                from i in _db.ProductImages.AsNoTracking()
                join f in _db.Files on i.FileId equals f.Id
                where i.ProductId == productId
                orderby i.SortOrder
                select new ProductImageDto(i.FileId, i.SortOrder, f.ContentType))
            .ToListAsync(cancellationToken);
        return new ProductDto(
            product.Id, product.Name, product.Sku, product.UnitId, product.Mrp, product.SellingPrice, product.HsnCode, product.TaxType, product.TaxOnDefault,
            category.Name, category.Profile, unit.Code, unit.Decimals, ToDto(product.Rates), images, stock.Id, stock.OnHandQty, product.CreatedAt, product.UpdatedAt, product.Version)
        {
            Barcode = product.Barcode,
            CategoryId = product.CategoryId,
            GlobalCategoryId = product.GlobalCategoryId,
            BrandId = product.BrandId,
            Description = product.Description,
            VisibleOnWebsite = product.VisibleOnWebsite,
            Active = product.Active,
            CostPrice = product.CostPrice,
            WholesalePrice = product.WholesalePrice,
            Compliance = values is null ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(values),
            CategoryIsGlobal = product.GlobalCategoryId is not null,
            BrandName = brandName,
            // shortcut(BE-050): no stock movement exists before WB-1.4.2, so stock on hand stands for "has moved"; upgrade there.
            UnitLocked = stock.OnHandQty != 0,
        };
    }

    internal static GstRatesDto ToDto(GstRates rates) => new(rates.Cgst, rates.Sgst, rates.Igst);

    /// <summary>The name and compliance profile of the product's category, own or global.</summary>
    internal async Task<(string Name, ComplianceProfileCode Profile)> CategoryOfAsync(Product product, CancellationToken cancellationToken)
    {
        if (product.CategoryId is { } own)
        {
            var category = await _db.Categories.AsNoTracking().FirstAsync(c => c.Id == own, cancellationToken);
            return (category.Name, category.ProfileCode);
        }

        var global = await _db.GlobalCategories.AsNoTracking().FirstAsync(c => c.Id == product.GlobalCategoryId, cancellationToken);
        return (global.Name, global.ProfileCode);
    }

    /// <summary>The products matching a list query, without the order; also what an export holds.</summary>
    internal static IQueryable<Product> Filter(IQueryable<Product> products, ProductQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var term = SearchTerm.Parse(query.Q);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (term is not null)
        {
            products = products.Where(p => p.Name.ToLower().Contains(term) || p.Sku.ToLower().StartsWith(term) || (p.Barcode != null && p.Barcode.ToLower().StartsWith(term)));
        }
#pragma warning restore CA1304, CA1311, CA1862

        if (query.CategoryId is { } categoryId)
        {
            products = products.Where(p => p.CategoryId == categoryId || p.GlobalCategoryId == categoryId);
        }

        if (query.Active is { } active)
        {
            products = products.Where(p => p.Active == active);
        }

        return query.VisibleOnWebsite is { } visible ? products.Where(p => p.VisibleOnWebsite == visible) : products;
    }

    private static Dictionary<string, object?> Pick(ProductSummaryDto item, List<string> fields)
    {
        var picked = new Dictionary<string, object?> { ["id"] = item.Id };
        foreach (var field in fields)
        {
            picked[field] = SummaryFields[field](item);
        }

        return picked;
    }

    private static List<string>? ParseFields(string? fields)
    {
        if (string.IsNullOrWhiteSpace(fields))
        {
            return null;
        }

        var names = fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => !f.Equals("id", StringComparison.OrdinalIgnoreCase)).ToList();
        var unknown = names.Where(f => !SummaryFields.ContainsKey(f)).ToList();
        if (unknown.Count > 0)
        {
            throw new ValidationFailedException("fields", $"Unknown field: {string.Join(", ", unknown)}. Allowed: id, {string.Join(", ", SummaryFields.Keys)}.");
        }

        // The names as the contract spells them.
        return [.. names.Select(f => SummaryFields.Keys.First(k => k.Equals(f, StringComparison.OrdinalIgnoreCase))).Distinct()];
    }

    /// <summary>Adds stock, unit, category and main image to a page of products, one query per table.</summary>
    private async Task<List<ProductSummaryDto>> SummariesAsync(IReadOnlyList<Product> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(p => p.Id).ToList();
        var unitIds = rows.Select(p => p.UnitId).Distinct().ToList();
        var ownIds = rows.Where(p => p.CategoryId != null).Select(p => p.CategoryId!.Value).Distinct().ToList();
        var globalIds = rows.Where(p => p.GlobalCategoryId != null).Select(p => p.GlobalCategoryId!.Value).Distinct().ToList();
        var stock = await _db.StockItems.AsNoTracking()
            .Where(s => s.ItemType == StockItemType.FinishedGood && ids.Contains(s.RefId))
            .ToDictionaryAsync(s => s.RefId, cancellationToken);
        var units = await _db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Code, cancellationToken);
        var own = await _db.Categories.AsNoTracking().Where(c => ownIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var global = await _db.GlobalCategories.AsNoTracking().Where(c => globalIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var images = await _db.ProductImages.AsNoTracking()
            .Where(i => i.SortOrder == 0 && ids.Contains(i.ProductId))
            .ToDictionaryAsync(i => i.ProductId, i => i.FileId, cancellationToken);
        return [.. rows.Select(p => new ProductSummaryDto(
            p.Id, p.Name, p.Sku,
            p.CategoryId is { } c ? own[c] : global[p.GlobalCategoryId!.Value],
            units[p.UnitId], p.Mrp, p.SellingPrice, p.HsnCode, p.TaxOnDefault, ToDto(p.Rates),
            stock[p.Id].OnHandQty, p.Active, p.VisibleOnWebsite, stock[p.Id].Id, p.UpdatedAt, p.Version)
        {
            Barcode = p.Barcode,
            MainImageFileId = images.TryGetValue(p.Id, out var image) ? image : null,
        })];
    }
}
