using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Products;

/// <summary>The plan's product limit and the usage it is shown with (TS-016 step 9, REQ-010, REQ-007 AC 2).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-154")]
public sealed class ProductLimitTests : SubscriptionTestBase
{
    private Guid _unit;
    private Guid _category;

    public ProductLimitTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task TheThirdProductOfTwo_IsRefused_ADeactivationFreesOne_AndAReactivationAtTheLimitIsRefused()
    {
        var (platform, admin) = await StartAsync(maxProducts: 2);
        var first = await ExpectAsync(CreateAsync(admin, "P-1"), HttpStatusCode.Created);
        await ExpectAsync(CreateAsync(admin, "P-2"), HttpStatusCode.Created);

        var problem = await ExpectAsync(CreateAsync(admin, "P-3"), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("plan-limit-reached", problem.GetProperty("code").GetString());
        Assert.Equal(("products", 2, 2), (problem.GetProperty("limit").GetString(), problem.GetProperty("used").GetInt32(), problem.GetProperty("max").GetInt32()));
        Assert.Contains("Upgrade", problem.GetProperty("upgradeHint").GetString(), StringComparison.Ordinal);
        Assert.Equal("2", await ScalarAsync("select count(*)::text from products"));

        // An inactive product does not count: deactivate one and a new one fits.
        var inactive = Body("P-1");
        inactive["active"] = false;
        var deactivated = await ExpectAsync(admin.PutAsJsonAsync($"/v1/products/{first.GetProperty("id").GetGuid()}", Versioned(inactive, first)), HttpStatusCode.OK);
        await ExpectAsync(CreateAsync(admin, "P-3"), HttpStatusCode.Created);
        Assert.Equal(3, int.Parse(await ScalarAsync("select count(*)::text from products"), System.Globalization.CultureInfo.InvariantCulture));

        // Back to active would be the third active product.
        var active = Body("P-1");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"/v1/products/{first.GetProperty("id").GetGuid()}", Versioned(active, deactivated)), 422, "plan-limit-reached");

        // The usage is the number of active products, in both views.
        var usage = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/usage"), HttpStatusCode.OK);
        Assert.Equal((2, 2), (usage.GetProperty("products").GetInt32(), usage.GetProperty("maxProducts").GetInt32()));
        var mine = (await ExpectAsync(admin.GetAsync("/v1/company/subscription"), HttpStatusCode.OK)).GetProperty("usage").GetProperty("products");
        Assert.Equal((2, 2), (mine.GetProperty("used").GetInt32(), mine.GetProperty("max").GetInt32()));

        // Another company has no subscription and no limit; its products are not counted here.
        var other = await AsAsync(ChitraId);
        var otherUnit = IdOf(await ExpectAsync(CreateRawAsync(other, "/v1/units", new { code = "pcs", name = "Pieces", decimals = 0 }), HttpStatusCode.Created));
        var otherCategory = IdOf(await ExpectAsync(CreateRawAsync(other, "/v1/categories", new { name = "General", profileCode = "other" }), HttpStatusCode.Created));
        for (var i = 0; i < 3; i++)
        {
            await ExpectAsync(CreateRawAsync(other, "/v1/products", ProductBody(otherUnit, otherCategory, "Q-" + i)), HttpStatusCode.Created);
        }

        Assert.Equal(2, (await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/usage"), HttpStatusCode.OK)).GetProperty("products").GetInt32());
    }

    [Fact]
    public async Task ParallelCreates_AtOneOfTwo_LetExactlyOneThrough()
    {
        var (_, admin) = await StartAsync(maxProducts: 2);
        await ExpectAsync(CreateAsync(admin, "P-1"), HttpStatusCode.Created);

        var responses = await Task.WhenAll(Enumerable.Range(2, 6).Select(i => CreateAsync(admin, "P-" + i)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(response, 422, "plan-limit-reached");
        }

        Assert.Equal("2", await ScalarAsync("select count(*)::text from products where active"));
    }

    private static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    private static Dictionary<string, object?> Versioned(Dictionary<string, object?> body, JsonElement saved) =>
        new(body) { ["version"] = saved.GetProperty("version").GetInt64() };

    private static Task<HttpResponseMessage> CreateRawAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    private static Dictionary<string, object?> ProductBody(Guid unit, Guid category, string sku) => new()
    {
        ["name"] = "Item " + sku,
        ["sku"] = sku,
        ["categoryId"] = category,
        ["unitId"] = unit,
        ["mrp"] = 100,
        ["sellingPrice"] = 95,
        ["hsnCode"] = "2106",
        ["taxType"] = "exempt",
        ["taxOnDefault"] = false,
    };

    private Dictionary<string, object?> Body(string sku) => ProductBody(_unit, _category, sku);

    private Task<HttpResponseMessage> CreateAsync(HttpClient admin, string sku) => CreateRawAsync(admin, "/v1/products", Body(sku));

    private async Task<(HttpClient Platform, HttpClient Admin)> StartAsync(int maxProducts)
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = PlanBody(
            "Small",
            new { cycle = "monthly", price = 499, trialDays = 0, graceDays = 3, maxStaff = 5, maxProducts, ecommerce = false, modules = new[] { "products", "units", "categories" } });
        var planId = IdOf(await ExpectAsync(platform.PostAsJsonAsync(Plans, plan), HttpStatusCode.Created));
        await ApplyAsync(platform, CompanyA, "assign", planId);
        var admin = await AsAsync(AshaId);
        _unit = IdOf(await ExpectAsync(CreateRawAsync(admin, "/v1/units", new { code = "pcs", name = "Pieces", decimals = 0 }), HttpStatusCode.Created));
        _category = IdOf(await ExpectAsync(CreateRawAsync(admin, "/v1/categories", new { name = "General", profileCode = "other" }), HttpStatusCode.Created));
        return (platform, admin);
    }

    private async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
