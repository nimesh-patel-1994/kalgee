using System.Globalization;
using System.Text.Json;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Imports;
using Kalgee.Application.Tax;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Products.Imports;

/// <summary>
/// Products by SKU (TS-016 step 12). A row only becomes a <see cref="ProductWriteRequest"/>: every rule, the plan limit and the
/// writes are <see cref="ProductService"/>'s. A column the file leaves out keeps what the product has; an empty cell empties an optional
/// field. Images are not imported (OQ-52). One column per compliance field of any profile; only those of the category's profile are read.
/// </summary>
public sealed class ProductImportDefinition : IImportDefinition
{
    private const string Sku = "sku";
    private const string Name = "name";
    private const string Category = "category";
    private const string Brand = "brand";
    private const string Unit = "unit";
    private const string BarcodeColumn = "barcode";
    private const string Description = "description";
    private const string Mrp = "mrp";
    private const string SellingPrice = "sellingPrice";
    private const string CostPrice = "costPrice";
    private const string WholesalePrice = "wholesalePrice";
    private const string HsnCode = "hsnCode";
    private const string TaxTypeColumn = "taxType";
    private const string TaxRate = "taxRate";
    private const string VisibleOnWebsite = "visibleOnWebsite";
    private const string Active = "active";

    private const string ComplianceKeyPrefix = ComplianceRules.FieldPrefix;

    /// <summary>The compliance columns: each field code of the seeded profiles once, with its label.</summary>
    private static readonly IReadOnlyList<(string Code, string Label)> ComplianceColumns = ComplianceProfiles.All
        .SelectMany(p => JsonDocument.Parse(p.Fields).RootElement.EnumerateArray().Select(f => (Code: f.GetProperty("code").GetString()!, Label: f.GetProperty("label").GetString()!)))
        .DistinctBy(f => f.Code)
        .ToList();

    private readonly IAppDbContext _db;
    private readonly ProductService _products;
    private readonly ProductQueryService _query;
    private readonly IValidator<ProductWriteRequest> _validator;

    public ProductImportDefinition(IAppDbContext db, ProductService products, ProductQueryService query, IValidator<ProductWriteRequest> validator)
    {
        _db = db;
        _products = products;
        _query = query;
        _validator = validator;
    }

    public static IReadOnlyList<ImportColumn> ColumnList { get; } =
    [
        new(Sku, true, "SKU, up to 40 letters, digits and . _ / -; the record of the row"),
        new(Name, true, "Product name, up to 200 characters"),
        new(Category, true, "Your category, as Name or Parent > Child, or a global category name"),
        new(Brand, false, "Name of a brand of yours"),
        new(Unit, true, "Code of a unit of yours, such as pcs"),
        new(BarcodeColumn, false, "Barcode, up to 48 printable characters"),
        new(Description, false, "Description, up to 4000 characters"),
        new(Mrp, true, "Maximum retail price, up to 2 decimals"),
        new(SellingPrice, true, "Selling price, not above the MRP"),
        new(CostPrice, false, "Cost price"),
        new(WholesalePrice, false, "Wholesale price, not above the MRP"),
        new(HsnCode, true, "HSN code of 4 to 8 digits"),
        new(TaxTypeColumn, false, "taxable (default), nil-rated, exempt or zero-rated"),
        new(TaxRate, false, "IGST rate of a tax rate of the master, split in halves; empty uses the company default"),
        new(VisibleOnWebsite, false, "yes or no; a new product is visible"),
        new(Active, false, "yes or no; a new product is active"),
        .. ComplianceColumns.Select(c => new ImportColumn(c.Code, false, $"{c.Label}; read for categories whose profile asks for it")),
    ];

    public ImportEntity Entity => ImportEntity.Products;

    public IReadOnlyList<ImportColumn> Columns => ColumnList;

    public IReadOnlyList<IReadOnlyList<string>> Examples { get; } =
    [
        Example(new Dictionary<string, string>
        {
            [Sku] = "SAMPLE-BISCUIT-01", [Name] = "Sample Oat Biscuit 200 g", [Category] = "Sample Snacks", [Brand] = "Sample Foods", [Unit] = "pcs",
            [Mrp] = "100", [SellingPrice] = "95", [CostPrice] = "60", [HsnCode] = "1905", [TaxTypeColumn] = "taxable",
            ["vegStatus"] = "Vegetarian", ["ingredients"] = "Oats, wheat flour, sugar", ["nutrition"] = "Energy 450 kcal per 100 g",
            ["allergens"] = "Contains gluten", ["storage"] = "Store in a cool, dry place",
            ["manufacturer"] = "Sample Foods, 4 Sample Lane, Test City", ["genericName"] = "Biscuit", ["netQuantity"] = "200 g",
            ["consumerCare"] = "care@example.test",
        }),
        Example(new Dictionary<string, string>
        {
            [Sku] = "SAMPLE-TOOL-01", [Name] = "Sample Kitchen Tool", [Category] = "Sample Tools", [Unit] = "pcs",
            [Mrp] = "250", [SellingPrice] = "250", [HsnCode] = "8211", [TaxTypeColumn] = "taxable", [TaxRate] = "18",
        }),
    ];

    public string? NaturalKey(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(Sku) is { } sku ? ImportDefinitionExtensions.Key(sku) : null;
    }

    public string? ColumnOf(string problemCode) => problemCode switch
    {
        ProductProblemCodes.SkuTaken => Sku,
        ProductProblemCodes.BarcodeTaken => BarcodeColumn,
        ProductProblemCodes.PriceAboveMrp => SellingPrice,
        ProductProblemCodes.TaxDefaultsNotSet or TaxProblemCodes.InvalidTaxSplit or TaxProblemCodes.RateNotInTaxMaster => TaxRate,
        ProductProblemCodes.UnitLocked => Unit,
        _ => null,
    };

    public async Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        var key = ImportDefinitionExtensions.Key(values.Text(Sku));
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var existingId = await _db.Products.AsNoTracking().Where(p => p.Sku.ToLower() == key).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        var existing = existingId is { } id ? await _query.GetAsync(id, cancellationToken) : null;

        var category = await FindCategoryAsync(values.Text(Category)!, cancellationToken);
        var request = await BuildAsync(values, existing, category, cancellationToken);
        _validator.Validate(request, ColumnOfProperty);

        if (existing is null)
        {
            return new ImportOutcome(ImportRowAction.Create, (await Guard(() => _products.CreateAsync(request, TaxRateChangeSource.Import, cancellationToken))).Id);
        }

        if (Same(existing, request))
        {
            return new ImportOutcome(ImportRowAction.Unchanged, existing.Id);
        }

        var update = new ProductUpdateRequest
        {
            Name = request.Name,
            Sku = request.Sku,
            Barcode = request.Barcode,
            CategoryId = request.CategoryId,
            GlobalCategoryId = request.GlobalCategoryId,
            BrandId = request.BrandId,
            UnitId = request.UnitId,
            Description = request.Description,
            VisibleOnWebsite = request.VisibleOnWebsite,
            Active = request.Active,
            Mrp = request.Mrp,
            SellingPrice = request.SellingPrice,
            CostPrice = request.CostPrice,
            WholesalePrice = request.WholesalePrice,
            HsnCode = request.HsnCode,
            TaxType = request.TaxType,
            TaxOnDefault = request.TaxOnDefault,
            Rates = request.Rates,
            Compliance = request.Compliance,
            Version = existing.Version,
        };
        await Guard(() => _products.UpdateAsync(existing.Id, update, TaxRateChangeSource.Import, cancellationToken));
        return new ImportOutcome(ImportRowAction.Update, existing.Id);
    }

    public Task<long> CountAsync(string? q, CancellationToken cancellationToken) => Search(q).LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var products = await Search(q).OrderBy(p => p.Name.ToLower()).ThenBy(p => p.Id).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        var ids = products.Select(p => p.Id).ToList();
        var unitIds = products.Select(p => p.UnitId).Distinct().ToList();
        var brandIds = products.Where(p => p.BrandId != null).Select(p => p.BrandId!.Value).Distinct().ToList();
        var units = await _db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Code, cancellationToken);
        var brands = await _db.Brands.AsNoTracking().Where(b => brandIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, cancellationToken);
        var compliance = await _db.ProductCompliances.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Values, cancellationToken);
        var categoryNames = await CategoryNamesAsync(products, cancellationToken);

        return [.. products.Select(p =>
        {
            var values = compliance.TryGetValue(p.Id, out var json) ? JsonSerializer.Deserialize<Dictionary<string, string>>(json)! : [];
            IReadOnlyList<string?> row =
            [
                p.Sku, p.Name, categoryNames[p.Id], p.BrandId is { } b ? brands.GetValueOrDefault(b) : null, units[p.UnitId], p.Barcode, p.Description,
                Money(p.Mrp), Money(p.SellingPrice), p.CostPrice is { } cost ? Money(cost) : null, p.WholesalePrice is { } wholesale ? Money(wholesale) : null,
                p.HsnCode, TaxTypeText(p.TaxType),
                p.TaxType == TaxType.Taxable && !p.TaxOnDefault ? p.IgstRate.ToString("0.##", CultureInfo.InvariantCulture) : null,
                YesNo(p.VisibleOnWebsite), YesNo(p.Active),
                .. ComplianceColumns.Select(c => values.GetValueOrDefault(c.Code)),
            ];
            return row;
        })];
    }

    private static string[] Example(Dictionary<string, string> cells) => [.. ColumnList.Select(c => cells.GetValueOrDefault(c.Key, string.Empty))];

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string TaxTypeText(TaxType type) => type switch
    {
        TaxType.NilRated => "nil-rated",
        TaxType.ZeroRated => "zero-rated",
        TaxType.Exempt => "exempt",
        _ => "taxable",
    };

    private IQueryable<Product> Search(string? q) =>
        ProductQueryService.Filter(_db.Products.AsNoTracking(), new ProductQuery(null, null, q, null, null, null, null, null));

    /// <summary>The column of a property of the request.</summary>
    private static string ColumnOfProperty(string property) => property switch
    {
        nameof(ProductWriteRequest.CategoryId) or nameof(ProductWriteRequest.GlobalCategoryId) => Category,
        nameof(ProductWriteRequest.BrandId) => Brand,
        nameof(ProductWriteRequest.UnitId) => Unit,
        nameof(ProductWriteRequest.Rates) or "Rates.CgstRate" or "Rates.SgstRate" or "Rates.IgstRate" => TaxRate,
        nameof(ProductWriteRequest.TaxType) => TaxTypeColumn,
        _ => ImportDefinitionExtensions.CamelCase(property),
    };

    /// <summary>Compliance refusals name the column of the field, not <c>compliance.&lt;code&gt;</c>.</summary>
    private static async Task<T> Guard<T>(Func<Task<T>> write)
    {
        try
        {
            return await write();
        }
        catch (ValidationFailedException invalid) when (invalid.Errors.Keys.Any(k => k.StartsWith(ComplianceKeyPrefix, StringComparison.Ordinal)))
        {
            throw new ImportRowException([.. invalid.Errors.SelectMany(e => e.Value.Select(message => new ImportRowErrorDto(ImportProblemCodes.InvalidValue, message)
            {
                Column = e.Key.StartsWith(ComplianceKeyPrefix, StringComparison.Ordinal) ? e.Key[ComplianceKeyPrefix.Length..] : e.Key,
            }))]);
        }
    }

    private async Task<ProductWriteRequest> BuildAsync(ImportValues values, ProductDto? existing, CategoryRef category, CancellationToken cancellationToken)
    {
        var taxType = ParseTaxType(values.Text(TaxTypeColumn)) ?? existing?.TaxType ?? TaxType.Taxable;
        var (onDefault, rates) = ParseTax(values, existing, taxType);
        var profileFields = await ProfileCodesAsync(category.Profile, cancellationToken);
        var compliance = new Dictionary<string, string>();
        foreach (var code in profileFields)
        {
            var current = existing?.Compliance is { } saved && saved.TryGetValue(code, out var text) ? text : null;
            if (values.TextOr(code, current) is { } value)
            {
                compliance[code] = value;
            }
        }

        return new ProductWriteRequest
        {
            Name = values.Text(Name)!,
            Sku = values.Text(Sku)!,
            Barcode = values.TextOr(BarcodeColumn, existing?.Barcode),
            CategoryId = category.Own,
            GlobalCategoryId = category.Global,
            BrandId = values.Has(Brand) ? await FindBrandAsync(values.Text(Brand), cancellationToken) : existing?.BrandId,
            UnitId = await FindUnitAsync(values.Text(Unit)!, cancellationToken),
            Description = values.TextOr(Description, existing?.Description),
            VisibleOnWebsite = ParseBool(values.Text(VisibleOnWebsite), VisibleOnWebsite) ?? existing?.VisibleOnWebsite ?? true,
            Active = ParseBool(values.Text(Active), Active) ?? existing?.Active ?? true,
            Mrp = ParseMoney(values.Text(Mrp), Mrp)!.Value,
            SellingPrice = ParseMoney(values.Text(SellingPrice), SellingPrice)!.Value,
            CostPrice = values.Has(CostPrice) ? ParseMoney(values.Text(CostPrice), CostPrice) : existing?.CostPrice,
            WholesalePrice = values.Has(WholesalePrice) ? ParseMoney(values.Text(WholesalePrice), WholesalePrice) : existing?.WholesalePrice,
            HsnCode = values.Text(HsnCode)!,
            TaxType = taxType,
            TaxOnDefault = onDefault,
            Rates = rates,
            Compliance = compliance,
        };
    }

    /// <summary>
    /// Empty rate: the company default. A number: the IGST rate, split in halves. A file without the column leaves the rates of an
    /// existing product as they are.
    /// </summary>
    private static (bool OnDefault, GstRatesDto? Rates) ParseTax(ImportValues values, ProductDto? existing, TaxType taxType)
    {
        if (taxType != TaxType.Taxable)
        {
            if (values.Text(TaxRate) is not null)
            {
                throw new ImportRowException(TaxRate, ImportProblemCodes.InvalidValue, "taxRate applies to taxable products only.");
            }

            return (false, null);
        }

        if (!values.Has(TaxRate))
        {
            return existing is { TaxType: TaxType.Taxable, TaxOnDefault: false } ? (false, existing.Rates) : (true, null);
        }

        if (values.Text(TaxRate) is not { } text)
        {
            return (true, null);
        }

        var igst = ParseMoney(text, TaxRate)!.Value;
        var half = decimal.Round(igst / 2, 3);
        return (false, new GstRatesDto(half, half, igst));
    }

    private async Task<IReadOnlyList<string>> ProfileCodesAsync(ComplianceProfileCode profile, CancellationToken cancellationToken)
    {
        var fields = await _db.ComplianceProfiles.AsNoTracking().Where(p => p.Code == profile).Select(p => p.Fields).FirstAsync(cancellationToken);
        return [.. ComplianceField.ParseAll(fields).Select(f => f.Code)];
    }

    private static bool Same(ProductDto saved, ProductWriteRequest wanted) =>
        saved.Name == wanted.Name.Trim() && saved.Sku == wanted.Sku && saved.Barcode == wanted.Barcode
        && saved.CategoryId == wanted.CategoryId && saved.GlobalCategoryId == wanted.GlobalCategoryId && saved.BrandId == wanted.BrandId
        && saved.UnitId == wanted.UnitId && saved.Description == wanted.Description.TrimToNull()
        && saved.VisibleOnWebsite == wanted.VisibleOnWebsite && saved.Active == wanted.Active
        && saved.Mrp == wanted.Mrp && saved.SellingPrice == wanted.SellingPrice && saved.CostPrice == wanted.CostPrice && saved.WholesalePrice == wanted.WholesalePrice
        && saved.HsnCode == wanted.HsnCode && saved.TaxType == wanted.TaxType && saved.TaxOnDefault == wanted.TaxOnDefault
        && (wanted.TaxType != TaxType.Taxable || wanted.TaxOnDefault || saved.Rates == wanted.Rates)
        && SameCompliance(saved.Compliance, wanted.Compliance);

    private static bool SameCompliance(IReadOnlyDictionary<string, string>? saved, IReadOnlyDictionary<string, string>? wanted)
    {
        var a = saved ?? new Dictionary<string, string>();
        var b = (wanted ?? new Dictionary<string, string>()).Where(v => v.Value.Trim().Length > 0).ToDictionary(v => v.Key, v => v.Value.Trim());
        return a.Count == b.Count && a.All(v => b.TryGetValue(v.Key, out var other) && other == v.Value);
    }

    private static decimal? ParseMoney(string? text, string column) => text is null ? null
        : decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ImportRowException(column, ImportProblemCodes.InvalidValue, $"{column} is a number.");

    private static bool? ParseBool(string? text, string column) => ImportDefinitionExtensions.Key(text) switch
    {
        "" => null,
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => throw new ImportRowException(column, ImportProblemCodes.InvalidValue, $"{column} is yes or no."),
    };

    private static TaxType? ParseTaxType(string? text) => ImportDefinitionExtensions.Key(text) switch
    {
        "" => null,
        "taxable" => TaxType.Taxable,
        "nil-rated" => TaxType.NilRated,
        "exempt" => TaxType.Exempt,
        "zero-rated" => TaxType.ZeroRated,
        _ => throw new ImportRowException(TaxTypeColumn, ImportProblemCodes.InvalidValue, "taxType is taxable, nil-rated, exempt or zero-rated."),
    };

    private async Task<Guid> FindUnitAsync(string code, CancellationToken cancellationToken)
    {
        var key = ImportDefinitionExtensions.Key(code);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return await _db.Units.AsNoTracking().Where(u => u.Code.ToLower() == key).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken)
#pragma warning restore CA1304, CA1311, CA1862
            ?? throw new ImportRowException(Unit, ImportProblemCodes.UnknownUnit, "No unit of yours has this code.");
    }

    private async Task<Guid?> FindBrandAsync(string? name, CancellationToken cancellationToken)
    {
        if (name is null)
        {
            return null;
        }

        var key = ImportDefinitionExtensions.Key(name);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return await _db.Brands.AsNoTracking().Where(b => b.Name.ToLower() == key).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(cancellationToken)
#pragma warning restore CA1304, CA1311, CA1862
            ?? throw new ImportRowException(Brand, ImportProblemCodes.InvalidValue, "No brand of yours has this name.");
    }

    /// <summary>"Name" is an own top-level category, else a global one; "Parent > Child" is an own category under that parent, else a global one.</summary>
    private async Task<CategoryRef> FindCategoryAsync(string text, CancellationToken cancellationToken)
    {
        var parts = text.Split('>', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2 || parts.Any(p => p.Length == 0))
        {
            throw new ImportRowException(Category, ImportProblemCodes.InvalidValue, "category is Name or Parent > Child.");
        }

        var name = ImportDefinitionExtensions.Key(parts[^1]);
        var parent = parts.Length == 2 ? ImportDefinitionExtensions.Key(parts[0]) : null;
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var own = await _db.Categories.AsNoTracking()
            .Where(c => c.Name.ToLower() == name
                && (parent == null
                    ? c.ParentId == null && c.GlobalParentId == null
                    : _db.Categories.Any(p => p.Id == c.ParentId && p.Name.ToLower() == parent)
                        || _db.GlobalCategories.Any(p => p.Id == c.GlobalParentId && p.Name.ToLower() == parent)))
            .Select(c => new CategoryRef(c.Id, null, c.ProfileCode))
            .FirstOrDefaultAsync(cancellationToken);
        if (own is not null)
        {
            return own;
        }

        var global = await _db.GlobalCategories.AsNoTracking()
            .Where(c => c.Name.ToLower() == name && (parent == null || _db.GlobalCategories.Any(p => p.Id == c.ParentId && p.Name.ToLower() == parent)))
            .Select(c => new CategoryRef(null, c.Id, c.ProfileCode))
            .Take(2)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return global.Count switch
        {
            1 => global[0],
            0 => throw new ImportRowException(Category, ImportProblemCodes.InvalidValue, "No category of yours or global category has this name."),
            _ => throw new ImportRowException(Category, ImportProblemCodes.InvalidValue, "Several global categories have this name; write Parent > Child."),
        };
    }

    /// <summary>The category text of each exported product, in the form <see cref="FindCategoryAsync"/> reads.</summary>
    private async Task<Dictionary<Guid, string>> CategoryNamesAsync(List<Product> products, CancellationToken cancellationToken)
    {
        var ownIds = products.Where(p => p.CategoryId != null).Select(p => p.CategoryId!.Value).Distinct().ToList();
        var globalIds = products.Where(p => p.GlobalCategoryId != null).Select(p => p.GlobalCategoryId!.Value).Distinct().ToList();
        var own = await _db.Categories.AsNoTracking().Where(c => ownIds.Contains(c.Id)).ToListAsync(cancellationToken);
        var global = await _db.GlobalCategories.AsNoTracking().Where(c => globalIds.Contains(c.Id)).ToListAsync(cancellationToken);
        var parentIds = own.Where(c => c.ParentId != null).Select(c => c.ParentId!.Value).ToList();
        var globalParentIds = own.Where(c => c.GlobalParentId != null).Select(c => c.GlobalParentId!.Value).Concat(global.Where(c => c.ParentId != null).Select(c => c.ParentId!.Value)).Distinct().ToList();
        var parents = await _db.Categories.AsNoTracking().Where(c => parentIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var globalParents = await _db.GlobalCategories.AsNoTracking().Where(c => globalParentIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var names = new Dictionary<Guid, string>();
        foreach (var product in products)
        {
            if (product.CategoryId is { } ownId)
            {
                var c = own.First(x => x.Id == ownId);
                var parentName = c.ParentId is { } p ? parents.GetValueOrDefault(p) : c.GlobalParentId is { } g ? globalParents.GetValueOrDefault(g) : null;
                names[product.Id] = parentName is null ? c.Name : $"{parentName} > {c.Name}";
            }
            else
            {
                var c = global.First(x => x.Id == product.GlobalCategoryId);
                names[product.Id] = c.ParentId is { } p && globalParents.TryGetValue(p, out var parentName) ? $"{parentName} > {c.Name}" : c.Name;
            }
        }

        return names;
    }

    private sealed record CategoryRef(Guid? Own, Guid? Global, ComplianceProfileCode Profile);
}
