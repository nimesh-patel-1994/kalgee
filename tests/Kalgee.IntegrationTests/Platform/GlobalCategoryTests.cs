using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Compliance profiles and the global category master (TS-011 step 6, REQ-015).</summary>
[Trait("Batch", "WB-1.2.3")]
[Trait("Scenario", "BE-T-086")]
public sealed class GlobalCategoryTests : CompanyTestBase
{
    private const string Categories = "/v1/platform/global-categories";
    private const string Profiles = "/v1/platform/compliance-profiles";

    public GlobalCategoryTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task FoodCategory_LeadsToTheFssaiFieldsOfItsProfile()
    {
        var platform = await AsAsync(SuperAdminId);
        var sweets = await CreateAsync(platform, "Sweets", "food");

        var profiles = (await ExpectAsync(platform.GetAsync(Profiles), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(["food", "packaged", "other"], profiles.Select(p => Text(p, "code")));
        var food = profiles.Single(p => Text(p, "code") == Text(sweets, "profileCode")).GetProperty("fields").EnumerateArray().ToList();
        // FSSAI and, from WB-1.4.1 (OQ-38), the Legal Metrology fields of packaged food.
        Assert.Equal(
            ["vegStatus", "ingredients", "nutrition", "allergens", "storage", "manufacturer", "genericName", "netQuantity", "consumerCare", "countryOfOrigin"],
            food.Select(f => Text(f, "code")));
        Assert.Equal("choice", Text(food[0], "type"));
        Assert.Equal(2, food[0].GetProperty("choices").GetArrayLength());
        Assert.False(food[1].TryGetProperty("choices", out _));
        Assert.Equal(
            ["manufacturer", "genericName", "netQuantity", "consumerCare", "countryOfOrigin", "dimensions"],
            profiles[1].GetProperty("fields").EnumerateArray().Select(f => Text(f, "code")));
        Assert.Empty(profiles[2].GetProperty("fields").EnumerateArray());
    }

    [Fact]
    public async Task NamesAreUniqueUnderTheirParent_AndThereAreTwoLevels()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = Id(await CreateAsync(platform, "Food", "food"));
        var goods = Id(await CreateAsync(platform, "Goods", "other"));
        var child = Id(await CreateAsync(platform, "Snacks", "food", food));

        await ExpectProblemAsync(PostAsync(platform, " food ", "other"), 409, "category-name-taken");
        await ExpectProblemAsync(PostAsync(platform, "SNACKS", "food", food), 409, "category-name-taken");
        await CreateAsync(platform, "Snacks", "packaged", goods);
        await ExpectProblemAsync(PostAsync(platform, "Chips", "food", child), 422, "invalid-parent");
        await ExpectProblemAsync(PostAsync(platform, "Chips", "food", Guid.NewGuid()), 422, "invalid-parent");
        await ExpectProblemAsync(PostAsync(platform, " ", "food"), 400, "validation-failed");

        var all = await ExpectAsync(platform.GetAsync(Categories), HttpStatusCode.OK);
        Assert.Equal(["Food", "Goods", "Snacks", "Snacks"], all.GetProperty("items").EnumerateArray().Select(c => Text(c, "name")));
        var under = await ExpectAsync(platform.GetAsync($"{Categories}?parentId={food}&q=SNA"), HttpStatusCode.OK);
        Assert.Equal([child], under.GetProperty("items").EnumerateArray().Select(Id));
    }

    [Fact]
    public async Task Update_NeedsTheVersion_AndKeepsTheLevels()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = await CreateAsync(platform, "Food", "food");
        var goods = await CreateAsync(platform, "Goods", "other");
        var child = await CreateAsync(platform, "Snacks", "food", Id(food));

        // A category with sub-categories stays on top; no category is its own parent.
        await ExpectProblemAsync(PutAsync(platform, food, "Food", "food", Id(goods)), 422, "invalid-parent");
        await ExpectProblemAsync(PutAsync(platform, goods, "Goods", "other", Id(goods)), 422, "invalid-parent");
        await ExpectProblemAsync(PutAsync(platform, goods, "FOOD", "other"), 409, "category-name-taken");
        var moved = await ExpectAsync(PutAsync(platform, child, "Snacks", "packaged", Id(goods)), HttpStatusCode.OK);

        Assert.Equal((Id(goods), "packaged"), (moved.GetProperty("parentId").GetGuid(), Text(moved, "profileCode")));
        await ExpectProblemAsync(PutAsync(platform, child, "Snacks", "food"), 409, "conflict-version");
    }

    [Fact]
    public async Task Delete_IsRefusedWhileThereAreSubCategories()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = Id(await CreateAsync(platform, "Food", "food"));
        var child = Id(await CreateAsync(platform, "Snacks", "food", food));

        await ExpectProblemAsync(platform.DeleteAsync($"{Categories}/{food}"), 422, "category-in-use");
        await ExpectAsync(platform.DeleteAsync($"{Categories}/{child}"), HttpStatusCode.NoContent);
        await ExpectAsync(platform.DeleteAsync($"{Categories}/{food}"), HttpStatusCode.NoContent);
        await ExpectProblemAsync(platform.DeleteAsync($"{Categories}/{food}"), 404, "not-found");
        Assert.Equal(
            ["create", "create", "delete", "delete"],
            (await AuditRowsAsync()).Where(a => a.EntityType == "globalCategory").Select(a => a.Action).Order());
    }

    [Fact]
    public async Task ParallelCreatesOfOneName_MakeOneCategory()
    {
        var platform = await AsAsync(SuperAdminId);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(platform, "Food", "food")));

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict],
            answers.Select(a => a.StatusCode).Order());
        Array.ForEach(answers, a => a.Dispose());
    }

    [Fact]
    public async Task Master_IsForTheSuperAdminOnly()
    {
        var admin = await AsAsync(AshaId);

        await ExpectProblemAsync(admin.GetAsync(Categories), 403, "forbidden");
        await ExpectProblemAsync(admin.GetAsync(Profiles), 403, "forbidden");
        await ExpectProblemAsync(PostAsync(admin, "Food", "food"), 403, "forbidden");
        await ExpectProblemAsync(admin.DeleteAsync($"{Categories}/{Guid.NewGuid()}"), 403, "forbidden");
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string name, string profileCode, Guid? parentId = null) =>
        client.PostAsJsonAsync(Categories, new { name, profileCode, parentId });

    private static Task<JsonElement> CreateAsync(HttpClient client, string name, string profileCode, Guid? parentId = null) =>
        ExpectAsync(PostAsync(client, name, profileCode, parentId), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, JsonElement category, string name, string profileCode, Guid? parentId = null) =>
        client.PutAsJsonAsync($"{Categories}/{Id(category)}", new { name, profileCode, parentId, version = category.GetProperty("version").GetInt64() });

    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    private static string Text(JsonElement element, string property) => element.GetProperty(property).GetString()!;
}
