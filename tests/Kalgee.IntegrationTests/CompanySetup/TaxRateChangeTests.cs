using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The record and history of default tax changes (TS-014 steps 5 and 7, AC REQ-062 #3).</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-145")]
public sealed class TaxRateChangeTests : CatalogueTestBase
{
    private const string Defaults = "/v1/company/tax-defaults";
    private const string Changes = "/v1/tax/rate-changes";

    public TaxRateChangeTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task EveryChangeOfTheRatesIsRecordedOnce_WithOldNewWhoAndWhen_NewestFirst()
    {
        var admin = await AsAsync(AshaId);
        var first = await SaveAsync(admin, 6, 6, 12, 0);
        var firstAt = Factory.Clock.UtcNow;
        // The same rates again, and a change of the price setting alone: neither is a rate change.
        var same = await SaveAsync(admin, 6, 6, 12, VersionOf(first));
        var inclusive = await SaveAsync(admin, 6, 6, 12, VersionOf(same), inclusive: true);
        Advance(TimeSpan.FromMinutes(1));
        var changed = await SaveAsync(admin, 9, 9, 18, VersionOf(inclusive), inclusive: true);
        Assert.Equal(0, changed.GetProperty("productsUpdated").GetInt32());
        // A refused save leaves no record.
        await ExpectProblemAsync(admin.PutAsJsonAsync(Defaults, Body(6, 6, 12, VersionOf(first))), 409, "conflict-version");

        var page = await ExpectAsync(admin.GetAsync(Changes), HttpStatusCode.OK);

        Assert.Equal(2, page.GetProperty("totalCount").GetInt32());
        var rows = page.GetProperty("items").EnumerateArray().ToList();
        var latest = rows[0];
        Assert.Equal(("default", "manual", 0), (Str(latest, "scope"), Str(latest, "source"), latest.GetProperty("productsAffected").GetInt32()));
        Assert.Equal((6m, 6m, 12m), Rates(latest, "oldRates"));
        Assert.Equal((9m, 9m, 18m), Rates(latest, "newRates"));
        Assert.Equal(AshaId, latest.GetProperty("changedById").GetGuid());
        Assert.Equal((await UserRowAsync(AshaId)).FullName, Str(latest, "changedByName"));
        Assert.False(latest.GetProperty("viaImpersonation").GetBoolean());
        Assert.Equal(firstAt.AddMinutes(1), latest.GetProperty("changedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Equal(JsonValueKind.Null, latest.GetProperty("productId").ValueKind);
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("oldRates").ValueKind);
        Assert.Equal((6m, 6m, 12m), Rates(rows[1], "newRates"));

        // Filters: the scope, and from inclusive with to exclusive.
        Assert.Equal(2, (await ItemsAsync(admin, $"{Changes}?scope=default")).Count);
        Assert.Empty(await ItemsAsync(admin, $"{Changes}?scope=product"));
        var upTo = Uri.EscapeDataString(firstAt.AddMinutes(1).ToString("O"));
        Assert.Equal(JsonValueKind.Null, Assert.Single(await ItemsAsync(admin, $"{Changes}?to={upTo}")).GetProperty("oldRates").ValueKind);
        await ExpectProblemAsync(admin.GetAsync($"{Changes}?scope=all"), 400, "validation-failed");
        await ExpectProblemAsync(admin.GetAsync($"{Changes}?from=2024-01-01T00:00:00Z"), 400, "validation-failed");
        await ExpectProblemAsync(admin.GetAsync($"{Changes}?pageSize=101"), 400, "validation-failed");

        // Another company sees only its own; a staff member needs tax:view.
        Assert.Empty(await ItemsAsync(await AsAsync(ChitraId), Changes));
        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "Tara Tax", await AddRoleAsync(CompanyA, "Tax viewer", "tax:view")));
        Assert.Equal(2, (await ItemsAsync(viewer, Changes)).Count);
        await ExpectProblemAsync((await AsAsync(await AddStaffAsync(CompanyA, "Noa None"))).GetAsync(Changes), 403, "forbidden");

        // The record is not audited a second time.
        Assert.DoesNotContain(await AuditRowsAsync(), a => a.EntityType == "taxRateChange");
    }

    [Fact]
    public async Task TheDefaultsAreNotSavedWhenTheRecordCannotBeWritten()
    {
        var admin = await AsAsync(AshaId);
        await Factory.ExecuteAsOwnerAsync("alter table tax_rate_changes add constraint ck_test_refuse check (new_igst <> 18)");

        using var failed = await admin.PutAsJsonAsync(Defaults, Body(9, 9, 18, 0));

        Assert.False(failed.IsSuccessStatusCode);
        Assert.Equal("0", await ScalarAsync("select count(*)::text from company_tax_defaults"));
    }

    [Fact]
    public async Task TheApplicationRoleCannotChangeOrRemoveARecord()
    {
        await SaveAsync(await AsAsync(AshaId), 6, 6, 12, 0);

        foreach (var sql in new[] { "update tax_rate_changes set new_igst = 1", "delete from tax_rate_changes", "truncate tax_rate_changes" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync(sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        Assert.Equal("1", await ScalarAsync("select count(*)::text from tax_rate_changes"));
    }

    private static object Body(decimal cgst, decimal sgst, decimal igst, long version, bool inclusive = false) =>
        new { cgstRate = cgst, sgstRate = sgst, igstRate = igst, pricesIncludeTax = inclusive, version };

    private static Task<JsonElement> SaveAsync(HttpClient client, decimal cgst, decimal sgst, decimal igst, long version, bool inclusive = false) =>
        ExpectAsync(client.PutAsJsonAsync(Defaults, Body(cgst, sgst, igst, version, inclusive)), HttpStatusCode.OK);

    private static (decimal, decimal, decimal) Rates(JsonElement change, string name)
    {
        var rates = change.GetProperty(name);
        return (rates.GetProperty("cgstRate").GetDecimal(), rates.GetProperty("sgstRate").GetDecimal(), rates.GetProperty("igstRate").GetDecimal());
    }
}
