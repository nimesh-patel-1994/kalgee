using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Importing;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Products;

/// <summary>Helpers of the product tests (TS-016). Test data only.</summary>
public abstract class ProductTestBase : ImportTestBase
{
    protected const string Products = "/v1/products";
    protected const string TaxDefaults = "/v1/company/tax-defaults";
    protected const string Files = "/v1/files";

    protected ProductTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>The fields a Food product has to carry (FSSAI and Legal Metrology).</summary>
    protected static Dictionary<string, string> FoodCompliance() => new()
    {
        ["vegStatus"] = "Vegetarian",
        ["ingredients"] = "Oats, wheat flour",
        ["nutrition"] = "Energy 450 kcal per 100 g",
        ["allergens"] = "Contains gluten",
        ["storage"] = "Store in a cool, dry place",
        ["manufacturer"] = "Sample Foods, 4 Sample Lane, Test City",
        ["genericName"] = "Biscuit",
        ["netQuantity"] = "200 g",
        ["consumerCare"] = "care@example.test",
    };

    /// <summary>A valid product of the "other" kind on the company default tax; tests change what they test.</summary>
    protected static Dictionary<string, object?> Body(Guid unitId, Guid categoryId, string sku = "SKU-1", string name = "Sample Item") => new()
    {
        ["name"] = name,
        ["sku"] = sku,
        ["categoryId"] = categoryId,
        ["unitId"] = unitId,
        ["mrp"] = 100,
        ["sellingPrice"] = 95,
        ["hsnCode"] = "2106",
        ["taxType"] = "taxable",
        ["taxOnDefault"] = true,
    };

    protected static async Task<Guid> UnitAsync(HttpClient admin, string code = "pcs", int decimals = 0) =>
        IdOf(await CreateAsync(admin, "/v1/units", new { code, name = code.ToUpperInvariant(), decimals }));

    protected static async Task<Guid> CategoryAsync(HttpClient admin, string name = "General", string profile = "other") =>
        IdOf(await CreateAsync(admin, "/v1/categories", new { name, profileCode = profile }));

    protected static async Task<JsonElement> SetDefaultsAsync(HttpClient admin, decimal half, long version = 0) =>
        await ExpectAsync(
            admin.PutAsJsonAsync(TaxDefaults, new { cgstRate = half, sgstRate = half, igstRate = half * 2, pricesIncludeTax = false, version }),
            HttpStatusCode.OK);

    /// <summary>A refusal with 400 that names each of the fields.</summary>
    protected static async Task ExpectInvalidAsync(Task<HttpResponseMessage> send, params string[] fields)
    {
        using var response = await send;
        await AssertProblemAsync(response, 400, "validation-failed");
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.All(fields, field => Assert.True(errors.TryGetProperty(field, out _), $"No error for {field}; there are {errors}."));
    }

    protected static Task<JsonElement> CreateProductAsync(HttpClient admin, Dictionary<string, object?> body) => CreateAsync(admin, Products, body);

    /// <summary>Opening stock of one batch of the product's stock item (TS-017 step 4); dummy cost and expiry.</summary>
    protected static Task<JsonElement> PostOpeningAsync(HttpClient admin, JsonElement product, decimal quantity, decimal unitCost = 10m) =>
        CreateAsync(admin, "/v1/stock/opening", new
        {
            stockItemId = product.GetProperty("stockItemId").GetGuid(),
            lines = new[] { new { quantity, unitCost, expiryDate = "2030-12-31" } },
        });

    protected static Task<JsonElement> GetProductAsync(HttpClient client, Guid productId) =>
        ExpectAsync(client.GetAsync($"{Products}/{productId}"), HttpStatusCode.OK);

    /// <summary>The product as an update request: the same body with its version.</summary>
    protected static Dictionary<string, object?> WithVersion(Dictionary<string, object?> body, JsonElement saved)
    {
        var update = new Dictionary<string, object?>(body) { ["version"] = VersionOf(saved) };
        return update;
    }

    protected static (decimal Cgst, decimal Sgst, decimal Igst) RatesOf(JsonElement product)
    {
        var rates = product.GetProperty("rates");
        return (rates.GetProperty("cgstRate").GetDecimal(), rates.GetProperty("sgstRate").GetDecimal(), rates.GetProperty("igstRate").GetDecimal());
    }

    protected static async Task<Guid> UploadImageAsync(HttpClient client, byte[] content, string fileName = "photo.png")
    {
        using var form = Upload(content, fileName, "product-image");
        return IdOf(await ExpectAsync(client.PostAsync(Files, form), HttpStatusCode.Created));
    }

    /// <summary>Gives company A a plan that allows <paramref name="maxProducts"/> active products.</summary>
    protected async Task LimitProductsAsync(int maxProducts)
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = new
        {
            name = "Small",
            planType = "inventory",
            cycles = new[]
            {
                new { cycle = "monthly", price = 499, trialDays = 0, graceDays = 3, maxStaff = 5, maxProducts, ecommerce = false, modules = new[] { "products", "units", "categories", "brands", "tax" } },
            },
        };
        var planId = IdOf(await ExpectAsync(platform.PostAsJsonAsync("/v1/platform/plans", plan), HttpStatusCode.Created));
        await ExpectAsync(
            platform.PostAsJsonAsync($"/v1/platform/companies/{CompanyA}/subscription/actions", new { action = "assign", reason = "Support request: assign", planId, cycle = "monthly" }),
            HttpStatusCode.OK);
    }

    protected async Task<HttpClient> StaffWithAsync(params string[] grants) =>
        await AsAsync(await AddStaffAsync(CompanyA, "Staff " + string.Join('+', grants).Replace(':', '.'), await AddRoleAsync(CompanyA, "Role " + string.Join('+', grants), grants)));
}
