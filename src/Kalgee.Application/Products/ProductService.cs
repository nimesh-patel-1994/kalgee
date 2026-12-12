using System.Data.Common;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Limits;
using Kalgee.Application.Tax;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kalgee.Application.Products;

/// <summary>
/// Creates, changes and deletes products (TS-016 steps 1 to 3, 6, 8 to 10). The request shape is checked before it gets here; this is
/// the part that needs the database: the records it names, the compliance fields of the category, the tax rates, the plan limit.
/// Works inside the transaction of the caller (an import row) or in its own.
/// </summary>
public sealed class ProductService
{
    private const string Savepoint = "product_write";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly ILimitService _limits;
    private readonly ProductTaxService _tax;
    private readonly ProductQueryService _query;

    public ProductService(IAppDbContext db, ILimitService limits, ProductTaxService tax, ProductQueryService query)
    {
        _db = db;
        _limits = limits;
        _tax = tax;
        _query = query;
    }

    public Task<ProductDto> CreateAsync(ProductWriteRequest request, CancellationToken cancellationToken) =>
        CreateAsync(request, TaxRateChangeSource.Manual, cancellationToken);

    /// <param name="request">The product.</param>
    /// <param name="source">Where the own rates came from: typed in, or an import file.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<ProductDto> CreateAsync(ProductWriteRequest request, TaxRateChangeSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resolved = await ResolveAsync(request, cancellationToken);
        var product = new Product { Name = string.Empty, Sku = string.Empty, HsnCode = string.Empty };
        Apply(product, request, resolved);

        await using var owned = await BeginAsync(cancellationToken);
        if (product.Active)
        {
            await _limits.EnsureCanCreateProductAsync(cancellationToken);
        }

        await ThrowIfTakenAsync(product, cancellationToken);
        _db.Products.Add(product);
        _db.ProductCompliances.Add(NewCompliance(product, resolved));
        _db.StockItems.Add(new StockItem { ItemType = StockItemType.FinishedGood, RefId = product.Id, UnitId = product.UnitId, HoldingKind = HoldingKind.Batch });
        if (!resolved.OnDefault && product.TaxType == TaxType.Taxable)
        {
            _tax.AddChange(product, null, source);
        }

        await SaveAsync(product, cancellationToken);
        await CommitAsync(owned, cancellationToken);
        return await _query.GetAsync(product.Id, cancellationToken);
    }

    public Task<ProductDto> UpdateAsync(Guid productId, ProductUpdateRequest request, CancellationToken cancellationToken) =>
        UpdateAsync(productId, request, TaxRateChangeSource.Manual, cancellationToken);

    public async Task<ProductDto> UpdateAsync(Guid productId, ProductUpdateRequest request, TaxRateChangeSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(product, request.Version);
        var resolved = await ResolveAsync(request, cancellationToken);
        var stock = await StockOfAsync(productId, cancellationToken);
        if (request.UnitId != product.UnitId && await HasMovedAsync(stock.Id, cancellationToken))
        {
            throw new BusinessRuleException(ProductProblemCodes.UnitLocked, "The unit cannot change once the product has had stock movements.");
        }

        var reactivated = request.Active && !product.Active;
        var oldRates = product.Rates;
        Apply(product, request, resolved);
        stock.UnitId = product.UnitId;
        var compliance = await _db.ProductCompliances.FirstOrDefaultAsync(c => c.Id == productId, cancellationToken);
        if (compliance is null)
        {
            _db.ProductCompliances.Add(NewCompliance(product, resolved));
        }
        else
        {
            compliance.ProfileCode = resolved.Profile;
            compliance.Values = resolved.ComplianceJson;
        }

        await using var owned = await BeginAsync(cancellationToken);
        if (reactivated)
        {
            await _limits.EnsureCanCreateProductAsync(cancellationToken);
        }

        await ThrowIfTakenAsync(product, cancellationToken);
        if (product.Rates != oldRates)
        {
            _tax.AddChange(product, oldRates, source);
        }

        await SaveAsync(product, cancellationToken);
        await CommitAsync(owned, cancellationToken);
        return await _query.GetAsync(productId, cancellationToken);
    }

    /// <summary>A product that never moved stock, had a label or had its rates changed is deleted with its stock row; any other is deactivated instead (OQ-40).</summary>
    public async Task DeleteAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken) ?? throw new NotFoundException();
        var stock = await StockOfAsync(productId, cancellationToken);
        if (await HasMovedAsync(stock.Id, cancellationToken) || await _db.TaxRateChanges.AnyAsync(c => c.ProductId == productId, cancellationToken)
            || await _db.Labels.AnyAsync(l => l.ProductId == productId, cancellationToken))
        {
            throw InUse();
        }

        var compliance = await _db.ProductCompliances.FirstOrDefaultAsync(c => c.Id == productId, cancellationToken);
        if (compliance is not null)
        {
            _db.ProductCompliances.Remove(compliance);
        }

        // A product that never moved can still have a low-stock alert (a minimum above zero); it goes with the product.
        _db.Alerts.RemoveRange(await _db.Alerts.Where(a => a.StockItemId == stock.Id).ToListAsync(cancellationToken));
        _db.StockItems.Remove(stock);
        _db.Products.Remove(product);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: "23503" })
        {
            // A rate change or label made meanwhile points at the product.
            throw InUse();
        }
    }

    private static BusinessRuleException InUse() =>
        new(ProductProblemCodes.ProductInUse, "The product has stock movements, labels or rate changes. Deactivate it instead.");

    private static ProductCompliance NewCompliance(Product product, Resolved resolved)
    {
        var compliance = new ProductCompliance { ProfileCode = resolved.Profile, Values = resolved.ComplianceJson };
        compliance.UseProduct(product.Id);
        return compliance;
    }

    private static void Apply(Product product, ProductWriteRequest request, Resolved resolved)
    {
        product.Name = request.Name.Trim();
        product.Sku = request.Sku;
        product.Barcode = request.Barcode;
        product.CategoryId = request.CategoryId;
        product.GlobalCategoryId = request.GlobalCategoryId;
        product.BrandId = request.BrandId;
        product.UnitId = request.UnitId;
        product.Description = request.Description.TrimToNull();
        product.VisibleOnWebsite = request.VisibleOnWebsite;
        product.Active = request.Active;
        product.CostPrice = request.CostPrice;
        product.Mrp = request.Mrp;
        product.SellingPrice = request.SellingPrice;
        product.WholesalePrice = request.WholesalePrice;
        product.HsnCode = request.HsnCode;
        product.TaxType = request.TaxType;
        product.TaxOnDefault = resolved.OnDefault;
        product.SetRates(resolved.Rates);
    }

    /// <summary>The records the request names, the compliance values of the category's profile, the prices and the tax rates.</summary>
    private async Task<Resolved> ResolveAsync(ProductWriteRequest request, CancellationToken cancellationToken)
    {
        if (!await _db.Units.AnyAsync(u => u.Id == request.UnitId, cancellationToken)
            || (request.BrandId is { } brandId && !await _db.Brands.AnyAsync(b => b.Id == brandId, cancellationToken)))
        {
            throw new NotFoundException();
        }

        var profileCode = request.CategoryId is { } own
            ? await _db.Categories.AsNoTracking().Where(c => c.Id == own).Select(c => (ComplianceProfileCode?)c.ProfileCode).FirstOrDefaultAsync(cancellationToken)
            : await _db.GlobalCategories.AsNoTracking().Where(c => c.Id == request.GlobalCategoryId).Select(c => (ComplianceProfileCode?)c.ProfileCode).FirstOrDefaultAsync(cancellationToken);
        var code = profileCode ?? throw new NotFoundException();
        var profile = await _db.ComplianceProfiles.AsNoTracking().FirstAsync(p => p.Code == code, cancellationToken);

        var fields = ComplianceField.ParseAll(profile.Fields);
        var values = (request.Compliance ?? new Dictionary<string, string>()).ToDictionary(v => v.Key, v => (string?)v.Value);
        var errors = ComplianceRules.Validate(fields, values);
        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }

        if (request.SellingPrice > request.Mrp || request.WholesalePrice > request.Mrp)
        {
            throw new BusinessRuleException(ProductProblemCodes.PriceAboveMrp, "The selling and wholesale prices cannot be above the MRP.");
        }

        // shortcut(BE-068): the default is read without a lock and before the write transaction opens, so a product saved on the default
        // while another request changes it can keep the old rates; upgrade when the Application layer can run FOR SHARE (relational EF) in the write transaction.
        var (onDefault, rates) = await _tax.ResolveAsync(request.TaxType, request.TaxOnDefault, request.Rates, cancellationToken);
        // Only the values of this profile's fields, trimmed and not empty, in the order of the profile.
        var kept = fields.Where(f => values.GetValueOrDefault(f.Code)?.Trim() is { Length: > 0 })
            .ToDictionary(f => f.Code, f => values[f.Code]!.Trim());
        return new Resolved(profile.Code, JsonSerializer.Serialize(kept, Json), onDefault, rates);
    }

    private async Task<StockItem> StockOfAsync(Guid productId, CancellationToken cancellationToken) =>
        await _db.StockItems.FirstAsync(s => s.ItemType == StockItemType.FinishedGood && s.RefId == productId, cancellationToken);

    /// <summary>A product has moved once its stock item has a ledger row (TS-016; unit lock and in-use).</summary>
    private Task<bool> HasMovedAsync(Guid stockItemId, CancellationToken cancellationToken) =>
        _db.StockMovements.AnyAsync(m => m.StockItemId == stockItemId, cancellationToken);

    /// <summary>The transaction of this write, or null when the caller (an import) has one already; the plan limit needs it either way.</summary>
    private async Task<IDbContextTransaction?> BeginAsync(CancellationToken cancellationToken) =>
        _db.Database.CurrentTransaction is null ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

    private async Task SaveAsync(Product product, CancellationToken cancellationToken)
    {
        var transaction = _db.Database.CurrentTransaction!;
        await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // The unique indexes are the real guard against a SKU or barcode taken meanwhile; the transaction is usable again at the savepoint.
            await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);
            await ThrowIfTakenAsync(product, cancellationToken);
            throw;
        }

        await transaction.ReleaseSavepointAsync(Savepoint, cancellationToken);
    }

    private async Task ThrowIfTakenAsync(Product product, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var sku = product.Sku.ToLower();
        if (await _db.Products.AnyAsync(p => p.Id != product.Id && p.Sku.ToLower() == sku, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(ProductProblemCodes.SkuTaken, "A product with this SKU already exists.");
        }

        if (product.Barcode is { } barcode && await _db.Products.AnyAsync(p => p.Id != product.Id && p.Barcode == barcode, cancellationToken))
        {
            throw new ConflictException(ProductProblemCodes.BarcodeTaken, "A product with this barcode already exists.");
        }
    }

    private sealed record Resolved(ComplianceProfileCode Profile, string ComplianceJson, bool OnDefault, GstRates Rates);
}
