using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Units and conversions over the API (TS-013 steps 1 to 3, BE-T-139).</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Scenario", "BE-T-139")]
public sealed class UnitEndpointTests : CompanyTestBase
{
    private const string Units = "/v1/units";
    private const string Conversions = "/v1/unit-conversions";

    public UnitEndpointTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task BoxesAndPieces_ConvertThroughTheApi_AndBaseUnitsStayLeaves()
    {
        var admin = await AsAsync(AshaId);
        var box = await CreateAsync(admin, "box", 0);
        var pcs = await CreateAsync(admin, "pcs", 0);
        var carton = await CreateAsync(admin, "carton", 0);
        var kg = await CreateAsync(admin, "kg", 3);
        await ExpectProblemAsync(PostAsync(admin, Units, new { code = "BOX", name = "Another", decimals = 0 }), 409, "unit-code-taken");
        await ExpectProblemAsync(PostAsync(admin, Units, new { code = "bad code", name = "Bad", decimals = 4 }), 400, "validation-failed");

        var conversion = await ExpectAsync(PostAsync(admin, Conversions, Conversion(box, pcs, 12)), HttpStatusCode.Created);

        // To a unit that converts itself, from a unit that is a base, and to itself: no chains, no loops.
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(carton, box, 4)), 422, "invalid-conversion");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(pcs, kg, 4)), 422, "invalid-conversion");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(kg, kg, 4)), 422, "invalid-conversion");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(box, kg, 4)), 409, "conversion-exists");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(carton, pcs, 0)), 400, "validation-failed");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(carton, pcs, 1.0000001m)), 400, "validation-failed");
        await ExpectProblemAsync(PostAsync(admin, Conversions, Conversion(Guid.NewGuid(), pcs, 2)), 404, "not-found");

        var converted = await ExpectAsync(admin.GetAsync($"{Units}/convert?quantity=2&fromUnitId={box}&toUnitId={pcs}"), HttpStatusCode.OK);
        Assert.Equal(24m, converted.GetProperty("result").GetDecimal());
        Assert.Equal("direct", converted.GetProperty("path").GetString());
        Assert.False(converted.GetProperty("rounded").GetBoolean());
        var back = await ExpectAsync(admin.GetAsync($"{Units}/convert?quantity=2&fromUnitId={pcs}&toUnitId={box}"), HttpStatusCode.OK);
        Assert.Equal((0m, true, "inverse"), (back.GetProperty("result").GetDecimal(), back.GetProperty("rounded").GetBoolean(), back.GetProperty("path").GetString()));
        await ExpectProblemAsync(admin.GetAsync($"{Units}/convert?quantity=1&fromUnitId={box}&toUnitId={kg}"), 422, "no-conversion");
        await ExpectProblemAsync(admin.GetAsync($"{Units}/convert?quantity=-1&fromUnitId={box}&toUnitId={pcs}"), 400, "validation-failed");

        var listed = (await ExpectAsync(admin.GetAsync($"{Units}?q=bo"), HttpStatusCode.OK)).GetProperty("items");
        var shown = Assert.Single(listed.EnumerateArray()).GetProperty("conversion");
        Assert.Equal(("pcs", 12m), (shown.GetProperty("toUnitCode").GetString(), shown.GetProperty("factor").GetDecimal()));
        var rows = (await ExpectAsync(admin.GetAsync(Conversions), HttpStatusCode.OK)).GetProperty("items");
        Assert.Equal("box", Assert.Single(rows.EnumerateArray()).GetProperty("fromUnitCode").GetString());

        await ExpectProblemAsync(admin.DeleteAsync($"{Units}/{box}"), 422, "unit-in-use");
        await ExpectProblemAsync(admin.DeleteAsync($"{Units}/{pcs}"), 422, "unit-in-use");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Conversions}/{conversion.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Units}/{box}")).StatusCode);
        await ExpectProblemAsync(admin.DeleteAsync($"{Units}/{box}"), 404, "not-found");
    }

    [Fact]
    public async Task Edit_NeedsTheVersionRead_AndAFreeCode_AndStaffNeedTheUnitsPermission()
    {
        var admin = await AsAsync(AshaId);
        var litre = await CreateAsync(admin, "l", 3);
        await CreateAsync(admin, "ml", 0);
        var version = (await ExpectAsync(admin.GetAsync(Units), HttpStatusCode.OK)).GetProperty("items")[0].GetProperty("version").GetInt64();

        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Units}/{litre}", new { code = "ML", name = "Litre", decimals = 3, version }), 409, "unit-code-taken");
        var saved = await ExpectAsync(admin.PutAsJsonAsync($"{Units}/{litre}", new { code = "ltr", name = " Litre ", decimals = 2, version }), HttpStatusCode.OK);
        Assert.Equal(("ltr", "Litre", 2), (saved.GetProperty("code").GetString(), saved.GetProperty("name").GetString(), saved.GetProperty("decimals").GetInt32()));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Units}/{litre}", new { code = "ltr", name = "Litre", decimals = 2, version }), 409, "conflict-version");

        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "Unit Viewer", await AddRoleAsync(CompanyA, "Unit viewers", "units:view")));
        await ExpectAsync(viewer.GetAsync(Units), HttpStatusCode.OK);
        await ExpectProblemAsync(PostAsync(viewer, Units, new { code = "g", name = "Gram", decimals = 0 }), 403, "forbidden");
    }

    private static object Conversion(Guid from, Guid to, decimal factor) => new { fromUnitId = from, toUnitId = to, factor };

    private static async Task<Guid> CreateAsync(HttpClient client, string code, int decimals) =>
        (await ExpectAsync(PostAsync(client, Units, new { code, name = code, decimals }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }
}
