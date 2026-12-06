using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Brands over the API (TS-013 step 10).</summary>
[Trait("Batch", "WB-1.3.2")]
[Trait("Scenario", "BE-T-095")]
public sealed class BrandTests : CatalogueTestBase
{
    private const string Brands = "/v1/brands";

    public BrandTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task ABrandNameIsUniqueInItsCompanyOnly_AndADeletedBrandIsGoneAndAudited()
    {
        var admin = await AsAsync(AshaId);
        var other = await AsAsync(ChitraId);
        var foods = await CreateAsync(admin, Brands, new { name = " Sample Foods " });
        var zed = await CreateAsync(admin, Brands, new { name = "zed" });

        await ExpectProblemAsync(PostAsync(admin, Brands, new { name = "SAMPLE FOODS" }), 409, "brand-name-taken");
        await CreateAsync(other, Brands, new { name = "Sample Foods" });
        await ExpectProblemAsync(PostAsync(admin, Brands, new { name = new string('x', 81) }), 400, "validation-failed");

        Assert.Equal(["Sample Foods", "zed"], (await ItemsAsync(admin, Brands)).Select(b => Str(b, "name")));
        Assert.Equal([IdOf(zed)], (await ItemsAsync(admin, $"{Brands}?q=ZE")).Select(IdOf));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Brands}/{IdOf(zed)}", new { name = "sample foods", version = VersionOf(zed) }), 409, "brand-name-taken");
        var renamed = await ExpectAsync(admin.PutAsJsonAsync($"{Brands}/{IdOf(zed)}", new { name = "Zed", version = VersionOf(zed) }), HttpStatusCode.OK);
        Assert.Equal("Zed", Str(renamed, "name"));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Brands}/{IdOf(zed)}", new { name = "Zed", version = VersionOf(zed) }), 409, "conflict-version");
        await ExpectProblemAsync(other.DeleteAsync($"{Brands}/{IdOf(foods)}"), 404, "not-found");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Brands}/{IdOf(foods)}")).StatusCode);

        await ExpectProblemAsync(admin.DeleteAsync($"{Brands}/{IdOf(foods)}"), 404, "not-found");
        Assert.Equal([IdOf(zed)], (await ItemsAsync(admin, Brands)).Select(IdOf));
        var audit = (await AuditRowsAsync()).Where(a => a.EntityType == "brand" && a.EntityId == IdOf(foods)).ToList();
        Assert.Equal(["create", "delete"], audit.Select(a => a.Action).Order());
        Assert.All(audit, a => Assert.Equal((CompanyA, AshaId), (a.CompanyId!.Value, a.ActorUserId!.Value)));
        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "Brand Viewer", await AddRoleAsync(CompanyA, "Brand viewers", "brands:view")));
        await ExpectProblemAsync(viewer.DeleteAsync($"{Brands}/{IdOf(zed)}"), 403, "forbidden");
    }
}
