using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Categories of a company beside the global ones (TS-013 steps 4 to 9).</summary>
[Trait("Batch", "WB-1.3.2")]
public sealed class CategoryTests : CatalogueTestBase
{
    private const string Categories = "/v1/categories";
    private const string GlobalCategories = "/v1/platform/global-categories";
    private const string Profiles = "/v1/reference/compliance-profiles";

    public CategoryTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-094")]
    public async Task GlobalAndOwnCategoriesAreListedTogether_AndTheGlobalOnesAreReadOnly()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = IdOf(await CreateAsync(platform, GlobalCategories, new { name = "Food", profileCode = "food" }));
        var admin = await AsAsync(AshaId);
        var own = await CreateAsync(admin, Categories, new { name = " Hardware ", profileCode = "other" });

        var listed = await ItemsAsync(admin, Categories);

        Assert.Equal(["Food", "Hardware"], listed.Select(c => Str(c, "name")));
        Assert.Equal([true, false], listed.Select(c => c.GetProperty("isGlobal").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, listed[0].GetProperty("version").ValueKind);
        Assert.Equal(VersionOf(own), VersionOf(listed[1]));
        Assert.Equal([food], (await ItemsAsync(admin, $"{Categories}?scope=global")).Select(IdOf));
        Assert.Equal([IdOf(own)], (await ItemsAsync(admin, $"{Categories}?scope=own")).Select(IdOf));
        Assert.Equal([IdOf(own)], (await ItemsAsync(admin, $"{Categories}?q=HARD")).Select(IdOf));
        var second = await ExpectAsync(admin.GetAsync($"{Categories}?page=2&pageSize=1"), HttpStatusCode.OK);
        Assert.Equal((2L, IdOf(own)), (second.GetProperty("totalCount").GetInt64(), IdOf(second.GetProperty("items")[0])));
        await ExpectProblemAsync(admin.GetAsync($"{Categories}?scope=mine"), 400, "validation-failed");

        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Categories}/{food}", new { name = "Mine now", profileCode = "other", version = 0 }), 422, "global-category-read-only");
        await ExpectProblemAsync(admin.DeleteAsync($"{Categories}/{food}"), 422, "global-category-read-only");
        await ExpectProblemAsync(admin.DeleteAsync($"{Categories}/{Guid.NewGuid()}"), 404, "not-found");

        // Another company sees the global category and nothing of this one.
        Assert.Equal([food], (await ItemsAsync(await AsAsync(ChitraId), Categories)).Select(IdOf));
    }

    [Fact]
    [Trait("Scenario", "BE-T-140")]
    public async Task SubCategoriesSitUnderAnOwnOrGlobalTopCategory_AndAUsedParentCannotGo()
    {
        var platform = await AsAsync(SuperAdminId);
        var food = IdOf(await CreateAsync(platform, GlobalCategories, new { name = "Food", profileCode = "food" }));
        var globalSnacks = IdOf(await CreateAsync(platform, GlobalCategories, new { name = "Snacks", profileCode = "food", parentId = food }));
        var admin = await AsAsync(AshaId);

        var sweets = await CreateAsync(admin, Categories, new { name = "Sweets", profileCode = "food", parentId = food });

        Assert.Equal((food, "Food", false), (sweets.GetProperty("parentId").GetGuid(), Str(sweets, "parentName"), sweets.GetProperty("isGlobal").GetBoolean()));
        Assert.Equal(food.ToString(), await ScalarAsync($"select global_parent_id::text from categories where id = '{IdOf(sweets)}' and parent_id is null"));
        Assert.Equal([globalSnacks, IdOf(sweets)], (await ItemsAsync(admin, $"{Categories}?parentId={food}")).Select(IdOf));
        Assert.Equal([food], (await ItemsAsync(admin, $"{Categories}?topLevelOnly=true")).Select(IdOf));

        // A global name at the same place is taken, at another place it is not.
        await ExpectProblemAsync(PostAsync(admin, Categories, new { name = "FOOD", profileCode = "other" }), 409, "category-name-taken");
        await ExpectProblemAsync(PostAsync(admin, Categories, new { name = "snacks", profileCode = "food", parentId = food }), 409, "category-name-taken");
        await ExpectProblemAsync(PostAsync(admin, Categories, new { name = "sweets", profileCode = "food", parentId = food }), 409, "category-name-taken");
        var tools = await CreateAsync(admin, Categories, new { name = "Snacks", profileCode = "other" });
        var drills = await CreateAsync(admin, Categories, new { name = "Sweets", profileCode = "other", parentId = IdOf(tools) });
        Assert.Equal("Snacks", Str(drills, "parentName"));
        await ExpectProblemAsync(PostAsync(admin, Categories, new { name = "SWEETS", profileCode = "other", parentId = IdOf(tools) }), 409, "category-name-taken");

        // Two levels only, and only under a category one may see.
        foreach (var parent in new[] { IdOf(drills), IdOf(sweets), globalSnacks, Guid.NewGuid() })
        {
            await ExpectProblemAsync(PostAsync(admin, Categories, new { name = "Third", profileCode = "other", parentId = parent }), 422, "invalid-parent");
        }

        await ExpectProblemAsync(PutAsync(admin, tools, "Snacks", IdOf(sweets)), 422, "invalid-parent");
        await ExpectProblemAsync(PutAsync(admin, tools, "Snacks", food), 422, "invalid-parent");
        await ExpectProblemAsync(PutAsync(admin, sweets, "Sweets", IdOf(sweets)), 422, "invalid-parent");
        await ExpectProblemAsync(PostAsync(admin, Categories, new { name = " ", profileCode = "other" }), 400, "validation-failed");

        // A move keeps one kind of parent, and needs the version read.
        var moved = await ExpectAsync(PutAsync(admin, sweets, "Candy", IdOf(tools)), HttpStatusCode.OK);
        Assert.Equal((IdOf(tools), "Candy", "Snacks"), (moved.GetProperty("parentId").GetGuid(), Str(moved, "name"), Str(moved, "parentName")));
        await ExpectProblemAsync(PutAsync(admin, sweets, "Candy", null), 409, "conflict-version");
        var back = await ExpectAsync(PutAsync(admin, moved, "Candy", food), HttpStatusCode.OK);
        Assert.Equal(food, back.GetProperty("parentId").GetGuid());

        await ExpectProblemAsync(admin.DeleteAsync($"{Categories}/{IdOf(tools)}"), 422, "category-in-use");

        // The platform cannot delete a global category a company has categories under, and can once they are gone.
        Assert.Equal(HttpStatusCode.NoContent, (await platform.DeleteAsync($"{GlobalCategories}/{globalSnacks}")).StatusCode);
        await ExpectProblemAsync(platform.DeleteAsync($"{GlobalCategories}/{food}"), 422, "category-in-use");
        foreach (var category in new[] { back, drills, tools })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Categories}/{IdOf(category)}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await platform.DeleteAsync($"{GlobalCategories}/{food}")).StatusCode);
        Assert.Empty(await ItemsAsync(admin, Categories));
    }

    [Fact]
    [Trait("Scenario", "BE-T-140")]
    public async Task AGlobalCategoryWithCompanyCategoriesUnderIt_CannotBeMovedUnderAnother()
    {
        var platform = await AsAsync(SuperAdminId);
        var spices = await CreateAsync(platform, GlobalCategories, new { name = "Spices", profileCode = "food" });
        var drinks = IdOf(await CreateAsync(platform, GlobalCategories, new { name = "Drinks", profileCode = "food" }));
        var admin = await AsAsync(AshaId);
        var own = await CreateAsync(admin, Categories, new { name = "Masala", profileCode = "food", parentId = IdOf(spices) });
        Task<HttpResponseMessage> MoveAsync(long version) => platform.PutAsJsonAsync(
            $"{GlobalCategories}/{IdOf(spices)}", new { name = "Spices", profileCode = "food", parentId = drinks, version });

        await ExpectProblemAsync(MoveAsync(VersionOf(spices)), 422, "category-in-use");

        Assert.Equal([drinks, IdOf(spices)], (await ItemsAsync(admin, $"{Categories}?topLevelOnly=true")).Select(IdOf));
        // Other changes of it stay possible.
        var renamed = await ExpectAsync(
            platform.PutAsJsonAsync($"{GlobalCategories}/{IdOf(spices)}", new { name = "Spices", profileCode = "other", version = VersionOf(spices) }),
            HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Categories}/{IdOf(own)}")).StatusCode);
        var moved = await ExpectAsync(MoveAsync(VersionOf(renamed)), HttpStatusCode.OK);
        Assert.Equal(drinks, moved.GetProperty("parentId").GetGuid());
    }

    [Fact]
    [Trait("Scenario", "BE-T-140")]
    public async Task ComplianceProfilesAreReadByAnySignedInUser_AndStaffNeedTheCategoryPermission()
    {
        var staff = await AsAsync(await AddStaffAsync(CompanyA, "No Rights"));

        var profiles = await ItemsAsync(staff, Profiles);

        Assert.Equal(["food", "packaged", "other"], profiles.Select(p => Str(p, "code")));
        Assert.NotEmpty(profiles[0].GetProperty("fields").EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Factory.CreateClient().GetAsync(Profiles)).StatusCode);
        await ExpectProblemAsync(staff.GetAsync(Categories), 403, "forbidden");
        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "Category Viewer", await AddRoleAsync(CompanyA, "Category viewers", "categories:view")));
        Assert.Empty(await ItemsAsync(viewer, Categories));
        await ExpectProblemAsync(PostAsync(viewer, Categories, new { name = "Tools", profileCode = "other" }), 403, "forbidden");
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, JsonElement category, string name, Guid? parentId) =>
        client.PutAsJsonAsync($"{Categories}/{IdOf(category)}", new { name, profileCode = "other", parentId, version = VersionOf(category) });
}
