using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Products;

/// <summary>Create, edit, read, list and delete of products over the API (TS-016, BE-050).</summary>
[Trait("Batch", "WB-1.4.1")]
public sealed class ProductTests : ProductTestBase
{
    public ProductTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-150")]
    public async Task ACreatedProduct_TakesTheDefaultTax_HasItsStockRow_AndSkuAndBarcodeAreUnique()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        var body = Body(unit, category);

        // No company default yet.
        await ExpectProblemAsync(PostAsync(admin, Products, body), 422, "tax-defaults-not-set");
        await SetDefaultsAsync(admin, 6);

        var created = await CreateProductAsync(admin, body);

        Assert.Equal((6m, 6m, 12m), RatesOf(created));
        Assert.Equal(("other", "General", "pcs", true, 0m, false), (Str(created, "profileCode"), Str(created, "categoryName"), Str(created, "unitCode"), created.GetProperty("taxOnDefault").GetBoolean(), created.GetProperty("onHandQty").GetDecimal(), created.GetProperty("unitLocked").GetBoolean()));
        Assert.True(created.GetProperty("active").GetBoolean());
        Assert.True(created.GetProperty("visibleOnWebsite").GetBoolean());
        Assert.NotEqual(Guid.Empty, created.GetProperty("stockItemId").GetGuid());
        Assert.Equal(["1"], [await ScalarAsync($"select count(*)::text from stock_items where ref_id = '{IdOf(created)}' and item_type = 'finished-good' and holding_kind = 'batch' and on_hand_qty = 0")]);
        Assert.Equal("0", await ScalarAsync("select count(*)::text from tax_rate_changes where scope = 'product'"));
        var reopened = await GetProductAsync(admin, IdOf(created));
        Assert.Equal(VersionOf(created), VersionOf(reopened));

        // A SKU differing only in case is the same SKU.
        var duplicate = Body(unit, category, sku: "sku-1");
        await ExpectProblemAsync(PostAsync(admin, Products, duplicate), 409, "sku-taken");

        // 8901234567890 has a right check digit, 8901234567891 has not.
        var withBarcode = Body(unit, category, "SKU-2");
        withBarcode["barcode"] = "8901234567890";
        await CreateProductAsync(admin, withBarcode);
        var sameBarcode = Body(unit, category, "SKU-3");
        sameBarcode["barcode"] = "8901234567890";
        await ExpectProblemAsync(PostAsync(admin, Products, sameBarcode), 409, "barcode-taken");
        var wrongDigit = Body(unit, category, "SKU-4");
        wrongDigit["barcode"] = "8901234567891";
        await ExpectInvalidAsync(PostAsync(admin, Products, wrongDigit), "barcode");

        // Own rates need a valid split and a rate of the tax master.
        var own = Body(unit, category, "SKU-5");
        own["taxOnDefault"] = false;
        own["rates"] = new { cgstRate = 2.5m, sgstRate = 2.5m, igstRate = 5m };
        var ownCreated = await CreateProductAsync(admin, own);
        Assert.Equal((2.5m, 2.5m, 5m), RatesOf(ownCreated));
        Assert.False(ownCreated.GetProperty("taxOnDefault").GetBoolean());
        own["sku"] = "SKU-6";
        own["rates"] = new { cgstRate = 2.5m, sgstRate = 3m, igstRate = 5.5m };
        await ExpectProblemAsync(PostAsync(admin, Products, own), 422, "invalid-tax-split");
        own["rates"] = new { cgstRate = 3.5m, sgstRate = 3.5m, igstRate = 7m };
        await ExpectProblemAsync(PostAsync(admin, Products, own), 422, "rate-not-in-tax-master");

        // The audit trail has the creation, by the Company Admin.
        var audit = (await AuditRowsAsync()).Where(a => a.EntityType == "product" && a.EntityId == IdOf(created)).ToList();
        Assert.Equal(["create"], audit.Select(a => a.Action));
        Assert.Equal((CompanyA, AshaId), (audit[0].CompanyId!.Value, audit[0].ActorUserId!.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-T-150")]
    public async Task AGlobalFoodCategory_GivesTheFoodProfile_AndAnotherCompanysUnitOrCategoryIsNotFound()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = IdOf(await CreateAsync(platform, "/v1/platform/global-categories", new { name = "Food", profileCode = "food" }));
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        await SetDefaultsAsync(admin, 6);

        var body = Body(unit, Guid.Empty, "FOOD-1");
        body.Remove("categoryId");
        body["globalCategoryId"] = food;
        body["compliance"] = FoodCompliance();
        var created = await CreateProductAsync(admin, body);

        Assert.Equal(("food", "Food", true), (Str(created, "profileCode"), Str(created, "categoryName"), created.GetProperty("categoryIsGlobal").GetBoolean()));
        Assert.Equal("Vegetarian", created.GetProperty("compliance").GetProperty("vegStatus").GetString());

        var other = await AsAsync(ChitraId);
        var otherUnit = await UnitAsync(other, "kg", 3);
        var otherCategory = await CategoryAsync(other);
        var withForeignUnit = Body(otherUnit, await CategoryAsync(admin, "Mine"), "FOREIGN-1");
        await ExpectProblemAsync(PostAsync(admin, Products, withForeignUnit), 404, "not-found");
        var withForeignCategory = Body(unit, otherCategory, "FOREIGN-2");
        await ExpectProblemAsync(PostAsync(admin, Products, withForeignCategory), 404, "not-found");
        await ExpectProblemAsync(other.GetAsync($"{Products}/{IdOf(created)}"), 404, "not-found");

        // Neither or both categories is a request error.
        var neither = Body(unit, Guid.Empty, "NONE-1");
        neither.Remove("categoryId");
        await ExpectInvalidAsync(PostAsync(admin, Products, neither), "categoryId");
    }

    [Fact]
    [Trait("Scenario", "BE-T-150")]
    public async Task Permissions_StaleVersion_AndTheDefaultsForStaff()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var created = await CreateProductAsync(admin, Body(unit, category));

        var viewer = await StaffWithAsync("products:view");
        await ExpectProblemAsync(PostAsync(viewer, Products, Body(unit, category, "SKU-V")), 403, "forbidden");
        await ExpectProblemAsync(viewer.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(Body(unit, category), created)), 403, "forbidden");
        await ExpectProblemAsync(viewer.DeleteAsync($"{Products}/{IdOf(created)}"), 403, "forbidden");
        Assert.Equal(IdOf(created), IdOf(await GetProductAsync(viewer, IdOf(created))));
        var defaults = await ExpectAsync(viewer.GetAsync($"{Products}/defaults"), HttpStatusCode.OK);
        Assert.Equal((true, 8, 2097152), (defaults.GetProperty("taxDefaultsConfigured").GetBoolean(), defaults.GetProperty("maxImages").GetInt32(), defaults.GetProperty("maxImageBytes").GetInt32()));
        Assert.Equal(6m, defaults.GetProperty("defaultRates").GetProperty("cgstRate").GetDecimal());
        Assert.False(defaults.GetProperty("fssaiLicenceConfigured").GetBoolean());

        var editor = await StaffWithAsync("products:view", "products:edit");
        var changed = Body(unit, category);
        changed["name"] = "Renamed";
        var updated = await ExpectAsync(editor.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(changed, created)), HttpStatusCode.OK);
        Assert.Equal("Renamed", Str(updated, "name"));
        Assert.NotEqual(VersionOf(created), VersionOf(updated));
        await ExpectProblemAsync(editor.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(changed, created)), 409, "conflict-version");
        await ExpectProblemAsync(editor.PutAsJsonAsync($"{Products}/{Guid.NewGuid()}", WithVersion(changed, created)), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-105")]
    public async Task APriceAboveTheMrp_ABadHsn_AndAMissingFssaiField_AreRefused_AndOtherNeedsNoCompliance()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var other = await CategoryAsync(admin);
        var food = await CategoryAsync(admin, "Snacks", "food");
        await SetDefaultsAsync(admin, 6);

        var dear = Body(unit, other, "DEAR-1");
        dear["sellingPrice"] = 105;
        await ExpectProblemAsync(PostAsync(admin, Products, dear), 422, "price-above-mrp");
        var dearWholesale = Body(unit, other, "DEAR-2");
        dearWholesale["wholesalePrice"] = 120;
        await ExpectProblemAsync(PostAsync(admin, Products, dearWholesale), 422, "price-above-mrp");

        var shortHsn = Body(unit, other, "HSN-1");
        shortHsn["hsnCode"] = "123";
        await ExpectInvalidAsync(PostAsync(admin, Products, shortHsn), "hsnCode");
        var newlineHsn = Body(unit, other, "HSN-2");
        newlineHsn["hsnCode"] = "1234\n"; // a trailing newline is not a digit: a 400, not the database CHECK
        await ExpectInvalidAsync(PostAsync(admin, Products, newlineHsn), "hsnCode");

        var foodBody = Body(unit, food, "FOOD-1");
        foodBody["compliance"] = new Dictionary<string, string> { ["vegStatus"] = "Vegetarian" };
        await ExpectInvalidAsync(PostAsync(admin, Products, foodBody), "compliance.ingredients", "compliance.manufacturer");

        // Other asks for nothing; the prices at the MRP are fine.
        var fine = Body(unit, other, "FINE-1");
        fine["sellingPrice"] = 100;
        fine["wholesalePrice"] = 100;
        await CreateProductAsync(admin, fine);
    }

    [Fact]
    [Trait("Scenario", "BE-T-151")]
    public async Task EachRequiredFieldOfTheProfile_IsRequired_AndAChangeOfCategoryDropsTheOtherProfilesValues()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var other = await CategoryAsync(admin);
        var food = await CategoryAsync(admin, "Snacks", "food");
        var packaged = await CategoryAsync(admin, "Boxed", "packaged");
        await SetDefaultsAsync(admin, 6);
        var all = FoodCompliance();

        foreach (var missing in all.Keys)
        {
            var values = all.Where(v => v.Key != missing).ToDictionary(v => v.Key, v => v.Value);
            var body = Body(unit, food, "FOOD-" + missing);
            body["compliance"] = values;
            await ExpectInvalidAsync(PostAsync(admin, Products, body), "compliance." + missing);
        }

        var foodBody = Body(unit, food, "FOOD-OK");
        foodBody["compliance"] = all;
        var saved = await CreateProductAsync(admin, foodBody);
        Assert.Equal(9, saved.GetProperty("compliance").EnumerateObject().Count());

        // Packaged: the Legal Metrology fields are required, the dimensions are not.
        var packagedValues = all.Where(v => v.Key is "manufacturer" or "genericName" or "netQuantity" or "consumerCare").ToDictionary(v => v.Key, v => v.Value);
        var packagedBody = Body(unit, packaged, "BOX-1");
        packagedBody["compliance"] = packagedValues;
        var box = await CreateProductAsync(admin, packagedBody);
        Assert.Equal("packaged", Str(box, "profileCode"));
        packagedBody["sku"] = "BOX-2";
        packagedBody["compliance"] = packagedValues.Concat([new KeyValuePair<string, string>("dimensions", "10 x 5 x 3 cm")]).ToDictionary(v => v.Key, v => v.Value);
        Assert.Equal("10 x 5 x 3 cm", (await CreateProductAsync(admin, packagedBody)).GetProperty("compliance").GetProperty("dimensions").GetString());

        // A code the profile does not have, a value too long, a choice that is none.
        var unknown = Body(unit, other, "OTHER-1");
        unknown["compliance"] = new Dictionary<string, string> { ["vegStatus"] = "Vegetarian" };
        await ExpectInvalidAsync(PostAsync(admin, Products, unknown), "compliance.vegStatus");
        var badChoice = Body(unit, food, "FOOD-BAD");
        badChoice["compliance"] = new Dictionary<string, string>(all) { ["vegStatus"] = "Sometimes" };
        await ExpectInvalidAsync(PostAsync(admin, Products, badChoice), "compliance.vegStatus");
        var tooLong = Body(unit, food, "FOOD-LONG");
        tooLong["compliance"] = new Dictionary<string, string>(all) { ["genericName"] = new string('x', 201) };
        await ExpectInvalidAsync(PostAsync(admin, Products, tooLong), "compliance.genericName");

        // Other with none is fine.
        await CreateProductAsync(admin, Body(unit, other, "OTHER-2"));

        // Food to Other: saved, and the food values are gone.
        var moved = Body(unit, other, "FOOD-OK");
        moved["compliance"] = new Dictionary<string, string>();
        var updated = await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(saved)}", WithVersion(moved, saved)), HttpStatusCode.OK);
        Assert.Equal("other", Str(updated, "profileCode"));
        Assert.Empty(updated.GetProperty("compliance").EnumerateObject());
        Assert.Equal("{}", await ScalarAsync($"select \"values\"::text from product_compliance where product_id = '{IdOf(saved)}'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-156")]
    public async Task TheListFiltersAndSorts_FieldsAreAnAllowList_AndOnlyAnUnusedProductIsDeleted()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var brand = IdOf(await CreateAsync(admin, "/v1/brands", new { name = "Sample Foods" }));
        var biscuit = Body(unit, category, "BIS-001", "Oat Biscuit");
        biscuit["barcode"] = "8901234567890";
        biscuit["brandId"] = brand;
        await CreateProductAsync(admin, biscuit);
        var b = await CreateProductAsync(admin, Body(unit, category, "TEA-001", "Masala Tea"));
        var c = await CreateProductAsync(admin, Body(unit, category, "TEA-002", "Green Tea"));

        async Task<List<string?>> NamesAsync(string query) => [.. (await ItemsAsync(admin, $"{Products}{query}")).Select(p => Str(p, "name"))];

        Assert.Equal(["Green Tea", "Masala Tea", "Oat Biscuit"], await NamesAsync(string.Empty));
        Assert.Equal(["Oat Biscuit"], await NamesAsync("?q=bis"));
        Assert.Equal(["Green Tea", "Masala Tea"], await NamesAsync("?q=TEA-0"));
        Assert.Equal(["Oat Biscuit"], await NamesAsync("?q=890123"));
        Assert.Equal(["Masala Tea", "Green Tea"], await NamesAsync("?q=tea&sort=-name"));
        Assert.Equal(["Green Tea", "Masala Tea", "Oat Biscuit"], (await NamesAsync("?sort=-updatedAt")).Order());

        var thin = await ItemsAsync(admin, $"{Products}?fields=id,name,onHandQty&q=bis");
        Assert.Equal(["id", "name", "onHandQty"], thin[0].EnumerateObject().Select(p => p.Name).Order());
        await ExpectInvalidAsync(admin.GetAsync($"{Products}?fields=passwordHash"), "fields");
        await ExpectInvalidAsync(admin.GetAsync($"{Products}?sort=cost"), "sort");

        // Inactive products are listed and filtered.
        var inactive = Body(unit, category, "OLD-001", "Old Item");
        inactive["active"] = false;
        inactive["visibleOnWebsite"] = false;
        await CreateProductAsync(admin, inactive);
        Assert.Equal(["Old Item"], await NamesAsync("?active=false"));
        Assert.Equal(["Old Item"], await NamesAsync("?visibleOnWebsite=false"));
        Assert.Equal(4, (await NamesAsync("?pageSize=100")).Count);
        Assert.Equal(["Green Tea", "Masala Tea", "Oat Biscuit"], await NamesAsync($"?categoryId={category}&active=true"));

        // A brand and a unit in use cannot be deleted; a category too.
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/brands/{brand}"), 422, "brand-in-use");
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/units/{unit}"), 422, "unit-in-use");
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/categories/{category}"), 422, "category-in-use");

        // A new product is deleted with its stock row.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Products}/{IdOf(c)}")).StatusCode);
        await ExpectProblemAsync(admin.GetAsync($"{Products}/{IdOf(c)}"), 404, "not-found");
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from stock_items where ref_id = '{IdOf(c)}'"));
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from product_compliance where product_id = '{IdOf(c)}'"));

        // One with a rate change of its own is kept: it is deactivated instead.
        var own = Body(unit, category, "OWN-001", "Own Rates");
        own["taxOnDefault"] = false;
        own["rates"] = new { cgstRate = 2.5m, sgstRate = 2.5m, igstRate = 5m };
        var withChange = await CreateProductAsync(admin, own);
        await ExpectProblemAsync(admin.DeleteAsync($"{Products}/{IdOf(withChange)}"), 422, "product-in-use");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Products}/{IdOf(withChange)}")).StatusCode);

        // A product that has moved stock is kept too, and its unit is locked (BE-T-159 closes shortcut(BE-050)).
        await PostOpeningAsync(admin, await GetProductAsync(admin, IdOf(b)), 5m);
        await ExpectProblemAsync(admin.DeleteAsync($"{Products}/{IdOf(b)}"), 422, "product-in-use");
        var stocked = await GetProductAsync(admin, IdOf(b));
        Assert.Equal((5m, true), (stocked.GetProperty("onHandQty").GetDecimal(), stocked.GetProperty("unitLocked").GetBoolean()));
        var otherUnit = await UnitAsync(admin, "box");
        var moveUnit = Body(otherUnit, category, "TEA-001", "Masala Tea");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(b)}", WithVersion(moveUnit, stocked)), 422, "unit-locked");

        // Before any stock, the unit can change, and the stock row follows.
        var free = await CreateProductAsync(admin, Body(unit, category, "FREE-1", "Free Unit"));
        var freed = await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(free)}", WithVersion(Body(otherUnit, category, "FREE-1", "Free Unit"), free)), HttpStatusCode.OK);
        Assert.Equal("box", Str(freed, "unitCode"));
        Assert.Equal(otherUnit.ToString(), await ScalarAsync($"select unit_id::text from stock_items where ref_id = '{IdOf(free)}'"));
    }

    // REQ-NFR-005: a price change shows the old and new price, the user and the time.
    [Fact]
    public async Task APriceChange_IsInTheAuditTrailWithTheOldAndNewPriceTheUserAndTheTime()
    {
        using var admin = await AsAsync(AshaId);
        await SetDefaultsAsync(admin, 9m);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        var created = await CreateProductAsync(admin, Body(unit, category));
        Advance(TimeSpan.FromMinutes(1));

        var changed = Body(unit, category);
        changed["mrp"] = 120;
        changed["sellingPrice"] = 110;
        await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(created)}", WithVersion(changed, created)), HttpStatusCode.OK);

        var page = await ExpectAsync(admin.GetAsync($"/v1/audit-log?entityId={IdOf(created)}"), HttpStatusCode.OK);
        var update = Assert.Single(page.GetProperty("items").EnumerateArray(), e => e.GetProperty("action").GetString() == "update");
        Assert.Equal(AshaId, update.GetProperty("actorUserId").GetGuid());
        Assert.Equal(Factory.Clock.UtcNow, update.GetProperty("occurredAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        var changes = update.GetProperty("changes");
        Assert.Equal(100, changes.GetProperty("mrp").GetProperty("old").GetDecimal());
        Assert.Equal(120, changes.GetProperty("mrp").GetProperty("new").GetDecimal());
        Assert.Equal(95, changes.GetProperty("sellingPrice").GetProperty("old").GetDecimal());
        Assert.Equal(110, changes.GetProperty("sellingPrice").GetProperty("new").GetDecimal());
    }
}
