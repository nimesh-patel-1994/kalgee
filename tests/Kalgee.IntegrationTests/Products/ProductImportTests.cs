using System.Net;

using Kalgee.Application.Products.Imports;
using Kalgee.Infrastructure.Spreadsheets;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Products;

/// <summary>Products as a file: preview, import, update by SKU and export (TS-016 step 12, BE-062). Test data only.</summary>
[Trait("Batch", "WB-1.4.1")]
public sealed class ProductImportTests : ProductTestBase
{
    private const string Header =
        "sku,name,category,brand,unit,barcode,description,mrp,sellingPrice,costPrice,wholesalePrice,hsnCode,taxType,taxRate,visibleOnWebsite,active,"
        + "vegStatus,ingredients,nutrition,allergens,storage,manufacturer,genericName,netQuantity,consumerCare";

    private const string Food = "Vegetarian,Oats and wheat,Energy 450 kcal,Gluten,Cool and dry,Sample Foods Test City,Biscuit,200 g,care@example.test";
    private const string NoFood = ",,,,,,,,";

    public ProductImportTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-155")]
    [Trait("Scenario", "BE-T-121")]
    public async Task APreviewMarksTheBadRows_TheImportCreatesTheGoodOnes_AndASecondFileUpdatesBySku()
    {
        var admin = await AsAsync(AshaId);
        await SetUpAsync(admin);

        var job = await UploadFileAsync(
            admin, "products",
            Header,
            $"SKU-1,Oat Biscuit,Snacks > Biscuits,Sample Foods,pcs,,Crunchy,100,95,60,,2106,,,yes,yes,{Food}",
            $"SKU-2,Hammer,Tools,,pcs,,,250,250,,,8205,taxable,18,yes,yes,{NoFood}",
            $"SKU-3,Global Snack,Food,,pcs,,,50,50,,,1905,,,yes,yes,{Food}",
            $"SKU-4,Bad Unit,Tools,,kg,,,10,10,,,8205,,,,,{NoFood}",
            "SKU-5,No Ingredients,Snacks,,pcs,,,10,10,,,1905,,,,,Vegetarian,,Energy,Gluten,Cool,Sample,Biscuit,200 g,care@example.test",
            $"SKU-6,No Hsn,Tools,,pcs,,,10,10,,,,,,,,{NoFood}",
            $"SKU-7,Short Hsn,Tools,,pcs,,,10,10,,,123,,,,,{NoFood}");

        Assert.Equal((7, 3, 4), Counts(job));
        var invalid = (await RowsAsync(admin, job, "invalid")).ToDictionary(r => r.GetProperty("rowNumber").GetInt32(), ErrorsOf);
        Assert.Equal([("unknown-unit", "unit")], invalid[5]);
        Assert.Equal([("invalid-value", "ingredients")], invalid[6]);
        Assert.Equal([("required", "hsnCode")], invalid[7]);
        Assert.Equal([("invalid-value", "hsnCode")], invalid[8]);
        Assert.Equal("0", await ScalarAsync("select count(*)::text from products"));

        var done = await ImportAsync(admin, job);

        Assert.Equal((3, 0, 0), Results(done));
        var biscuit = (await ItemsAsync(admin, $"{Products}?q=SKU-1")).Single();
        var saved = await GetProductAsync(admin, IdOf(biscuit));
        Assert.Equal(("food", "Biscuits", "Sample Foods", true, 9), (Str(saved, "profileCode"), Str(saved, "categoryName"), Str(saved, "brandName"), saved.GetProperty("taxOnDefault").GetBoolean(), saved.GetProperty("compliance").EnumerateObject().Count()));
        Assert.Equal((6m, 6m, 12m), RatesOf(saved));
        var hammer = await GetProductAsync(admin, IdOf((await ItemsAsync(admin, $"{Products}?q=SKU-2")).Single()));
        Assert.Equal(((9m, 9m, 18m), false), (RatesOf(hammer), hammer.GetProperty("taxOnDefault").GetBoolean()));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from tax_rate_changes where product_id = '{IdOf(hammer)}' and source = 'import' and new_igst = 18"));
        var global = await GetProductAsync(admin, IdOf((await ItemsAsync(admin, $"{Products}?q=SKU-3")).Single()));
        Assert.Equal(("Food", true), (Str(global, "categoryName"), global.GetProperty("categoryIsGlobal").GetBoolean()));
        Assert.Equal("3", await ScalarAsync("select count(*)::text from stock_items where item_type = 'finished-good'"));

        // The same SKUs again: one changes, one is the same, one has an empty rate and so goes back to the company default.
        var second = await UploadFileAsync(
            admin, "products",
            Header,
            $"sku-1,Oat Biscuit 200 g,Snacks > Biscuits,Sample Foods,pcs,,Crunchy,100,95,62,,2106,,,yes,yes,{Food}",
            $"SKU-2,Hammer,Tools,,pcs,,,250,250,,,8205,taxable,18,yes,yes,{NoFood}",
            $"SKU-3,Global Snack,Food,,pcs,,,50,50,,,1905,,,yes,yes,{Food}");
        Assert.Equal((3, 3, 0), Counts(second));
        Assert.Equal((0, 1, 2), Results(await ImportAsync(admin, second)));
        var renamed = await GetProductAsync(admin, IdOf(biscuit));
        Assert.Equal(("Oat Biscuit 200 g", 62m), (Str(renamed, "name"), renamed.GetProperty("costPrice").GetDecimal()));
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "product" && a.EntityId == IdOf(biscuit) && a.Action == "update" && a.ActorUserId == AshaId);

        var third = await UploadFileAsync(admin, "products", Header, $"SKU-2,Hammer,Tools,,pcs,,,250,250,,,8205,taxable,,yes,yes,{NoFood}");
        Assert.Equal((0, 1, 0), Results(await ImportAsync(admin, third)));
        var defaulted = await GetProductAsync(admin, IdOf(hammer));
        Assert.Equal(((6m, 6m, 12m), true), (RatesOf(defaulted), defaulted.GetProperty("taxOnDefault").GetBoolean()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-155")]
    public async Task AnExport_HasTheTemplateColumns_IsFormulaSafe_AndImportsAgainUnchanged()
    {
        var admin = await AsAsync(AshaId);
        await SetUpAsync(admin);
        var job = await UploadFileAsync(
            admin, "products",
            Header,
            $"SKU-1,Oat Biscuit,Snacks > Biscuits,Sample Foods,pcs,,Crunchy,100,95,60,,2106,,,yes,yes,{Food}",
            $"SKU-2,=1+1,Tools,,pcs,8901234567890,,250,250,,200,8205,taxable,18,no,no,{NoFood}",
            $"SKU-3,Global Snack,Food,,pcs,,,50,50,,,1905,,,yes,yes,{Food}");
        await ImportAsync(admin, job);

        foreach (var format in new[] { "xlsx", "csv" })
        {
            using var response = await admin.GetAsync($"/v1/exports/products?format={format}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var name = response.Content.Headers.ContentDisposition!.FileName!.Trim('"');
            var content = await response.Content.ReadAsByteArrayAsync();

            var sheet = new SpreadsheetReader().Read(name, content, 100);

            Assert.Equal(ProductImportDefinition.ColumnList.Select(c => c.Key), sheet.Header);
            Assert.Equal(["'=1+1", "Global Snack", "Oat Biscuit"], sheet.Rows.Select(r => r.Cells[1].Text));
            Assert.All(sheet.Rows.SelectMany(r => r.Cells), c => Assert.False(c.IsFormula));
            var again = await JobAsync(admin, IdOf(await ExpectAsync(SendFileAsync(admin, "products", content, name), HttpStatusCode.Created)));
            Assert.Equal((3, 3, 0), Counts(again));
            Assert.Equal((0, 0, 3), Results(await ImportAsync(admin, again)));
        }

        var found = await admin.GetStringAsync("/v1/exports/products?format=csv&q=global");
        Assert.Contains("Global Snack", found, StringComparison.Ordinal);
        Assert.DoesNotContain("Oat Biscuit", found, StringComparison.Ordinal);
        await ExpectProblemAsync((await StaffWithAsync("products:view")).GetAsync("/v1/exports/products?format=csv"), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-155")]
    public async Task ARowOverThePlanLimit_IsInvalid_AndTheFileNeedsTheTemplateColumns()
    {
        var admin = await AsAsync(AshaId);
        await LimitProductsAsync(2);
        await SetUpAsync(admin);

        var job = await UploadFileAsync(
            admin, "products",
            Header,
            $"SKU-1,One,Tools,,pcs,,,10,10,,,8205,,,,,{NoFood}",
            $"SKU-2,Two,Tools,,pcs,,,10,10,,,8205,,,,,{NoFood}",
            $"SKU-3,Three,Tools,,pcs,,,10,10,,,8205,,,,,{NoFood}");

        Assert.Equal((3, 2, 1), Counts(job));
        var refused = (await RowsAsync(admin, job, "invalid")).Single();
        Assert.Equal([("plan-limit-reached", null)], ErrorsOf(refused));
        Assert.Equal((2, 0, 0), Results(await ImportAsync(admin, job)));
        Assert.Equal("2", await ScalarAsync("select count(*)::text from products"));

        await ExpectProblemAsync(SendFileAsync(admin, "products", Csv("sku,name", "SKU-9,Nine")), 422, "template-mismatch");
    }

    private async Task SetUpAsync(HttpClient admin)
    {
        await UnitAsync(admin);
        await SetDefaultsAsync(admin, 6);
        await CreateAsync(admin, "/v1/brands", new { name = "Sample Foods" });
        var snacks = await CategoryAsync(admin, "Snacks", "food");
        await CreateAsync(admin, "/v1/categories", new { name = "Biscuits", profileCode = "food", parentId = snacks });
        await CategoryAsync(admin, "Tools");
        var platform = await AsAsync(SuperAdminId);
        await CreateAsync(platform, "/v1/platform/global-categories", new { name = "Food", profileCode = "food" });
    }
}
