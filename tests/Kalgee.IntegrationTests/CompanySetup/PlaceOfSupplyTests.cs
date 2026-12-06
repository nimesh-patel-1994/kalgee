using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The place of supply over the API (TS-014 step 8, REQ-085 AC 2, AC WB-1.3.3 #2). Dummy GSTINs.</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-100")]
public sealed class PlaceOfSupplyTests : CatalogueTestBase
{
    private const string Url = "/v1/tax/place-of-supply";

    public PlaceOfSupplyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task TheStatesDecide_AndAnAmountWithARateIsSplit()
    {
        // Company A is in state 24.
        var admin = await AsAsync(AshaId);

        var inter = await CalculateAsync(admin, new { buyerStateCode = "27" });
        Assert.Equal(("24", "27", "27", "inter-state"), States(inter));
        Assert.Empty(inter.GetProperty("components").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, inter.GetProperty("totalTax").ValueKind);

        var byGstin = await CalculateAsync(admin, new { buyerGstin = TestCompanies.Gstin("27", "BUYER0001Q"), amount = 112, ratePercent = 12, pricesIncludeTax = true });
        Assert.Equal(("24", "27", "27", "inter-state"), States(byGstin));
        Assert.Equal([("IGST", 12m, 12m)], Components(byGstin));
        Assert.Equal((100m, 12m, 112m), Totals(byGstin));

        var intra = await CalculateAsync(admin, new { buyerStateCode = "24", amount = 100, ratePercent = 12 });
        Assert.Equal(("24", "24", "24", "intra-state"), States(intra));
        Assert.Equal([("CGST", 6m, 6m), ("SGST", 6m, 6m)], Components(intra));
        Assert.Equal((100m, 12m, 112m), Totals(intra));

        var territory = await CalculateAsync(admin, new { buyerStateCode = "97" });
        Assert.Equal(("24", "97", "97", "inter-state"), States(territory));

        var sentSeller = await CalculateAsync(admin, new { sellerStateCode = "27", buyerStateCode = "27", ratePercent = 5 });
        Assert.Equal(("27", "27", "27", "intra-state"), States(sentSeller));
        Assert.Equal([2.5m, 2.5m], sentSeller.GetProperty("components").EnumerateArray().Select(c => c.GetProperty("ratePercent").GetDecimal()));

        var exempt = await CalculateAsync(admin, new { buyerStateCode = "27", amount = 100, ratePercent = 18, taxType = "exempt" });
        Assert.Equal([("IGST", 0m, 0m)], Components(exempt));
        Assert.Equal((100m, 0m, 100m), Totals(exempt));
    }

    [Fact]
    public async Task ThePriceSettingOfTheCompanyIsTheDefault()
    {
        var admin = await AsAsync(AshaId);
        await ExpectAsync(
            admin.PutAsJsonAsync("/v1/company/tax-defaults", new { cgstRate = 6, sgstRate = 6, igstRate = 12, pricesIncludeTax = true, version = 0 }),
            HttpStatusCode.OK);
        // Any signed-in user of the company, without a tax permission.
        var staff = await AsAsync(await AddStaffAsync(CompanyA, "Pia Plain"));

        var byDefault = await CalculateAsync(staff, new { buyerStateCode = "27", amount = 112, ratePercent = 12 });
        Assert.Equal((100m, 12m, 112m), Totals(byDefault));

        var sent = await CalculateAsync(staff, new { buyerStateCode = "27", amount = 112, ratePercent = 12, pricesIncludeTax = false });
        Assert.Equal((112m, 13.44m, 125.44m), Totals(sent));
    }

    [Fact]
    public async Task BadRequestsAreRefused_AndACallerWithoutACompanyNamesTheSeller()
    {
        var admin = await AsAsync(AshaId);
        var gstin = TestCompanies.Gstin("27", "BUYER0001Q");
        foreach (var body in new object[]
        {
            new { },
            new { buyerGstin = gstin, buyerStateCode = "24" },
            new { buyerGstin = gstin[..14] + (gstin[14] == '0' ? "1" : "0") },
            new { buyerStateCode = "96" },
            new { buyerStateCode = "27", sellerStateCode = "00" },
            new { buyerStateCode = "27", amount = -1, ratePercent = 12 },
            new { buyerStateCode = "27", amount = 1.005, ratePercent = 12 },
            new { buyerStateCode = "27", amount = 1, ratePercent = 101 },
        })
        {
            await ExpectProblemAsync(admin.PostAsJsonAsync(Url, body), 400, "validation-failed");
        }

        var platform = await AsAsync(SuperAdminId);
        await ExpectProblemAsync(platform.PostAsJsonAsync(Url, new { buyerStateCode = "27" }), 400, "validation-failed");
        var named = await CalculateAsync(platform, new { sellerStateCode = "27", buyerStateCode = "27", amount = 118, ratePercent = 18 });
        // Without a company there is no setting: the price is before tax.
        Assert.Equal((118m, 21.24m, 139.24m), Totals(named));
        await ExpectProblemAsync(Anonymous().PostAsJsonAsync(Url, new { buyerStateCode = "27" }), 401, "unauthenticated");
    }

    private static Task<JsonElement> CalculateAsync(HttpClient client, object body) =>
        ExpectAsync(client.PostAsJsonAsync(Url, body), HttpStatusCode.OK);

    private static (string?, string?, string?, string?) States(JsonElement result) =>
        (Str(result, "sellerStateCode"), Str(result, "buyerStateCode"), Str(result, "placeOfSupply"), Str(result, "supplyType"));

    private static IEnumerable<(string?, decimal, decimal)> Components(JsonElement result) =>
        result.GetProperty("components").EnumerateArray()
            .Select(c => (Str(c, "code"), c.GetProperty("ratePercent").GetDecimal(), c.GetProperty("amount").GetDecimal()));

    private static (decimal, decimal, decimal) Totals(JsonElement result) =>
        (result.GetProperty("taxableValue").GetDecimal(), result.GetProperty("totalTax").GetDecimal(), result.GetProperty("total").GetDecimal());
}
