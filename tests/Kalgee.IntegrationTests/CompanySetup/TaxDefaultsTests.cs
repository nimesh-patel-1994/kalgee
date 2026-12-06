using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Access;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The default tax of a company (TS-014 step 3) and its row in the Master Configuration (TS-012 step 7, OQ-22).</summary>
[Trait("Batch", "WB-1.3.2")]
[Trait("Scenario", "BE-T-143")]
public sealed class TaxDefaultsTests : CatalogueTestBase
{
    private const string Defaults = "/v1/company/tax-defaults";
    private const string Configuration = "/v1/company/master-configuration";

    public TaxDefaultsTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task TheDefaultsStartUnset_AreCheckedAgainstTheMaster_AndAreTheSameWhenReopened()
    {
        var admin = await AsAsync(AshaId);
        var start = await ExpectAsync(admin.GetAsync(Defaults), HttpStatusCode.OK);
        Assert.Equal(
            (false, "IN-GST", "INR", false, 0L),
            (start.GetProperty("configured").GetBoolean(), Str(start, "taxSystemCode"), Str(start, "currency"), start.GetProperty("pricesIncludeTax").GetBoolean(), VersionOf(start)));
        Assert.Equal(JsonValueKind.Null, start.GetProperty("igstRate").ValueKind);

        await ExpectProblemAsync(SaveAsync(admin, 6, 5, 11, 0), 422, "invalid-tax-split");
        await ExpectProblemAsync(SaveAsync(admin, 6, 6, 18, 0), 422, "invalid-tax-split");
        await ExpectProblemAsync(SaveAsync(admin, 3.5m, 3.5m, 7, 0), 422, "rate-not-in-tax-master");
        await ExpectProblemAsync(SaveAsync(admin, 0.0625m, 0.0625m, 0.125m, 0), 400, "validation-failed");
        await ExpectProblemAsync(SaveAsync(admin, 51, 51, 102, 0), 400, "validation-failed");
        await ExpectProblemAsync(SaveAsync(admin, 6, 6, 12, 5), 409, "conflict-version");
        Assert.Equal("0", await ScalarAsync("select count(*)::text from company_tax_defaults"));

        var saved = await ExpectAsync(SaveAsync(admin, 6, 6, 12, 0, inclusive: true), HttpStatusCode.OK);

        Assert.Equal((true, 6m, 6m, 12m, true), Values(saved));
        Assert.Equal(0, saved.GetProperty("productsUpdated").GetInt32());
        var reopened = await ExpectAsync(admin.GetAsync(Defaults), HttpStatusCode.OK);
        Assert.Equal(Values(saved), Values(reopened));
        Assert.Equal(VersionOf(saved), VersionOf(reopened));
        Assert.False(reopened.TryGetProperty("productsUpdated", out _));

        var changed = await ExpectAsync(SaveAsync(admin, 9, 9, 18, VersionOf(saved), inclusive: true), HttpStatusCode.OK);
        Assert.Equal((true, 9m, 9m, 18m, true), Values(changed));
        await ExpectProblemAsync(SaveAsync(admin, 6, 6, 12, VersionOf(saved)), 409, "conflict-version");

        var audit = (await AuditRowsAsync()).Where(a => a.EntityType == "companyTaxDefaults").ToList();
        Assert.Equal(["create", "update"], audit.Select(a => a.Action).Order());
        Assert.All(audit, a => Assert.Equal((CompanyA, AshaId), (a.CompanyId!.Value, a.ActorUserId!.Value)));
        var update = audit.Single(a => a.Action == "update").Changes!;
        Assert.Contains("igstRate", update, StringComparison.Ordinal);
        Assert.Contains("12", update, StringComparison.Ordinal);
        Assert.Contains("18", update, StringComparison.Ordinal);

        // Another company has its own, and can take the 0.25 % rate, whose halves have 3 decimals.
        var other = await AsAsync(ChitraId);
        Assert.False((await ExpectAsync(other.GetAsync(Defaults), HttpStatusCode.OK)).GetProperty("configured").GetBoolean());
        await ExpectAsync(SaveAsync(other, 0.125m, 0.125m, 0.25m, 0), HttpStatusCode.OK);
        Assert.Equal((true, 0.125m, 0.125m, 0.25m, false), Values(await ExpectAsync(other.GetAsync(Defaults), HttpStatusCode.OK)));
    }

    [Fact]
    public async Task OnlyTheCompanyAdminReadsAndSaves()
    {
        var grants = ModuleCatalogue.Everything.Grants.Select(g => g.ToString()).ToArray();
        var staff = await AsAsync(await AddStaffAsync(CompanyA, "All Rights", await AddRoleAsync(CompanyA, "Everything", grants)));

        await ExpectProblemAsync(SaveAsync(staff, 6, 6, 12, 0), 403, "forbidden");
        await ExpectProblemAsync(staff.GetAsync(Defaults), 403, "forbidden");
        var (actingAs, _) = await LoginAsAsync(await AsAsync(SuperAdminId), CompanyA);
        await ExpectProblemAsync(SaveAsync(actingAs, 6, 6, 12, 0), 403, "forbidden");
        Assert.Equal("0", await ScalarAsync("select count(*)::text from company_tax_defaults"));
    }

    [Fact]
    public async Task TheMasterConfigurationShowsTheDefaultTaxReadOnly_NotSetUntilSaved()
    {
        var admin = await AsAsync(AshaId);
        var before = await DefaultTaxAsync(admin);
        Assert.Equal((false, false, "not-set"), (before.GetProperty("active").GetBoolean(), before.GetProperty("editable").GetBoolean(), Str(before, "inactiveReason")));
        Assert.Empty(before.GetProperty("settings").EnumerateObject());

        await ExpectAsync(SaveAsync(admin, 0.125m, 0.125m, 0.25m, 0), HttpStatusCode.OK);

        var after = await DefaultTaxAsync(admin);
        Assert.Equal(
            (true, false, false, null),
            (after.GetProperty("active").GetBoolean(), after.GetProperty("editable").GetBoolean(), after.GetProperty("enabled").GetBoolean(), Str(after, "inactiveReason")));
        var settings = after.GetProperty("settings");
        Assert.Equal((0.125m, 0.125m, 0.25m), (Rate(settings, "cgstRate"), Rate(settings, "sgstRate"), Rate(settings, "igstRate")));
        Assert.NotNull(Str(after, "updatedAt"));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Configuration}/default_tax", new { enabled = true, version = 0 }), 422, "feature-managed-elsewhere");
        Assert.Equal("not-set", Str(await DefaultTaxAsync(await AsAsync(ChitraId)), "inactiveReason"));
    }

    private static decimal Rate(JsonElement item, string name) => item.GetProperty(name).GetDecimal();

    private static (bool, decimal, decimal, decimal, bool) Values(JsonElement defaults) =>
        (defaults.GetProperty("configured").GetBoolean(), Rate(defaults, "cgstRate"), Rate(defaults, "sgstRate"), Rate(defaults, "igstRate"),
            defaults.GetProperty("pricesIncludeTax").GetBoolean());

    private static async Task<JsonElement> DefaultTaxAsync(HttpClient admin) =>
        (await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK)).GetProperty("features").EnumerateArray().Single(f => Str(f, "code") == "default_tax");

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, decimal cgst, decimal sgst, decimal igst, long version, bool inclusive = false) =>
        client.PutAsJsonAsync(Defaults, new { cgstRate = cgst, sgstRate = sgst, igstRate = igst, pricesIncludeTax = inclusive, version });
}
