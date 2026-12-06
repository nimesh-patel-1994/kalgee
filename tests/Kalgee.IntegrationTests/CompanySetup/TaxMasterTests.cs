using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;
using Kalgee.Migrations.Seed;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The seeded tax master as a company reads it (TS-014 steps 1 and 2).</summary>
[Trait("Batch", "WB-1.3.2")]
[Trait("Scenario", "BE-T-098")]
public sealed class TaxMasterTests : CatalogueTestBase
{
    private const string Systems = "/v1/tax/systems";
    private const string Rates = "/v1/tax/rates";
    private const string Hsn = "/v1/tax/hsn-codes";
    private const string Defaults = "/v1/company/tax-defaults";

    public TaxMasterTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task ANewCompanyReadsIndiaGstWithItsRatesAndHsnHeadings()
    {
        var admin = await AsAsync(AshaId);

        var system = Assert.Single(await ItemsAsync(admin, Systems));
        var rates = await ItemsAsync(admin, Rates);

        Assert.Equal(("IN-GST", "IN", "INR"), (Str(system, "code"), Str(system, "countryCode"), Str(system, "currency")));
        Assert.Equal([0m, 0.25m, 3m, 5m, 12m, 18m, 28m, 40m], rates.Select(r => r.GetProperty("ratePercent").GetDecimal()));
        var twelve = rates.Single(r => Str(r, "code") == "GST12");
        Assert.Equal(("GST 12%", "IN-GST"), (Str(twelve, "name"), Str(twelve, "systemCode")));
        Assert.Equal(
            [("CGST", 6m, "intra-state"), ("SGST", 6m, "intra-state"), ("IGST", 12m, "inter-state")],
            twelve.GetProperty("components").EnumerateArray().Select(c => (Str(c, "code")!, c.GetProperty("ratePercent").GetDecimal(), Str(c, "appliesTo")!)));

        Assert.Equal(
            [0.125m, 0.125m, 0.25m],
            rates.Single(r => Str(r, "code") == "GST0.25").GetProperty("components").EnumerateArray().Select(c => c.GetProperty("ratePercent").GetDecimal()));

        var byCode = await ItemsAsync(admin, $"{Hsn}?q=090&pageSize=100");
        Assert.Contains(byCode, h => Str(h, "code") == "0902");
        Assert.All(byCode, h => Assert.StartsWith("090", Str(h, "code"), StringComparison.Ordinal));
        var byWords = await ItemsAsync(admin, $"{Hsn}?q=COFFEE BEANS");
        Assert.Equal("0901", Str(Assert.Single(byWords), "code"));
        var all = await ExpectAsync(admin.GetAsync(Hsn), HttpStatusCode.OK);
        Assert.Equal(TaxSeed.HsnCodes().Count, all.GetProperty("totalCount").GetInt32());
        Assert.Equal("0401", Str(all.GetProperty("items")[0], "code"));
        await ExpectProblemAsync(admin.GetAsync($"{Rates}?systemCode=XX-NONE"), 404, "not-found");
        await ExpectProblemAsync(admin.GetAsync($"{Hsn}?systemCode=XX-NONE"), 404, "not-found");
        await ExpectProblemAsync(admin.GetAsync($"{Rates}?systemCode={new string('x', 21)}"), 400, "validation-failed");

        var staff = await AsAsync(await AddStaffAsync(CompanyA, "No Tax"));
        await ExpectProblemAsync(staff.GetAsync(Systems), 403, "forbidden");
        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "Tax Viewer", await AddRoleAsync(CompanyA, "Tax viewers", "tax:view")));
        Assert.NotEmpty(await ItemsAsync(viewer, Rates));
    }

    [Fact]
    public async Task ASecondSystemStandsBesideGst_AndChangesNeitherItsRatesNorSavedDefaults()
    {
        var admin = await AsAsync(AshaId);
        await ExpectAsync(
            admin.PutAsJsonAsync(Defaults, new { cgstRate = 6, sgstRate = 6, igstRate = 12, pricesIncludeTax = true, version = 0 }), HttpStatusCode.OK);
        var rates = (await ExpectAsync(admin.GetAsync(Rates), HttpStatusCode.OK)).GetRawText();
        var defaults = await ExpectAsync(admin.GetAsync(Defaults), HttpStatusCode.OK);

        // As a later migration would add a country, run as the owner.
        await Factory.ExecuteAsOwnerAsync(
            """
            insert into tax_systems (id, code, name, country_code, currency) values (gen_random_uuid(), 'ZZ-VAT', 'Sample VAT', 'ZZ', 'ZZD');
            insert into tax_rates (id, tax_system_id, code, name, rate, components, sort_order)
                select gen_random_uuid(), id, 'VAT7', 'VAT 7%', 7, jsonb_build_array(), 1 from tax_systems where code = 'ZZ-VAT';
            """);
        // The seed runs again without adding or changing anything.
        await Factory.ExecuteAsOwnerAsync(TaxSeed.Insert);

        Assert.Equal(["IN-GST", "ZZ-VAT"], (await ItemsAsync(admin, Systems)).Select(s => Str(s, "code")));
        Assert.Equal(rates, (await ExpectAsync(admin.GetAsync(Rates), HttpStatusCode.OK)).GetRawText());
        Assert.Equal("VAT7", Str(Assert.Single(await ItemsAsync(admin, $"{Rates}?systemCode=ZZ-VAT")), "code"));
        Assert.Empty(await ItemsAsync(admin, $"{Hsn}?systemCode=ZZ-VAT"));
        Assert.Equal(defaults.GetRawText(), (await ExpectAsync(admin.GetAsync(Defaults), HttpStatusCode.OK)).GetRawText());
        // A rate of the other system is not a rate of the company's.
        await ExpectProblemAsync(
            admin.PutAsJsonAsync(Defaults, new { cgstRate = 3.5, sgstRate = 3.5, igstRate = 7, pricesIncludeTax = true, version = VersionOf(defaults) }),
            422,
            "rate-not-in-tax-master");
    }
}
