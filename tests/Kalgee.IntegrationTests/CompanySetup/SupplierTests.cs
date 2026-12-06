using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Suppliers and their GSTIN (TS-013 step 11). Every GSTIN, name and contact is made-up test data.</summary>
[Trait("Batch", "WB-1.3.2")]
public sealed class SupplierTests : CatalogueTestBase
{
    private const string Suppliers = "/v1/suppliers";
    private static readonly string Gstin = TestCompanies.Gstin("27", "SUPPL0001A");

    private static string Lower(string value) => new([.. value.Select(char.ToLowerInvariant)]);

    public SupplierTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-097")]
    public async Task TheStateComesFromTheGstin_AndAWrongGstinOrAnotherStateSavesNothing()
    {
        var admin = await AsAsync(AshaId);
        var wrongCheck = Gstin[..14] + (Gstin[14] == 'A' ? 'B' : 'A');

        var badGstin = await ExpectAsync(PostAsync(admin, Suppliers, new { name = "Wrong Check", gstin = wrongCheck }), HttpStatusCode.BadRequest);
        Assert.True(badGstin.GetProperty("errors").TryGetProperty("gstin", out _));
        var mismatch = await ExpectAsync(PostAsync(admin, Suppliers, new { name = "Wrong State", gstin = Gstin, stateCode = "24" }), HttpStatusCode.BadRequest);
        Assert.True(mismatch.GetProperty("errors").TryGetProperty("stateCode", out _));
        Assert.False(mismatch.GetProperty("errors").TryGetProperty("gstin", out _));
        Assert.Empty(await ItemsAsync(admin, Suppliers));

        var created = await CreateAsync(admin, Suppliers, new
        {
            name = " Sample Traders ",
            gstin = Lower(Gstin),
            contactPerson = "Test Person",
            phone = "+919800000001",
            email = "accounts@example.test",
            address = new { line1 = "4 Sample Lane", city = "Test City", pincode = "400001" },
            paymentTermsDays = 30,
        });

        Assert.Equal(
            ("Sample Traders", Gstin, "27", "Maharashtra", "SUPPL0001A"),
            (Str(created, "name"), Str(created, "gstin"), Str(created, "stateCode"), Str(created, "stateName"), Str(created, "pan")));
        var read = await ExpectAsync(admin.GetAsync($"{Suppliers}/{IdOf(created)}"), HttpStatusCode.OK);
        Assert.Equal(("Test City", 30, true), (Str(read.GetProperty("address"), "city"), read.GetProperty("paymentTermsDays").GetInt32(), read.GetProperty("active").GetBoolean()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-141")]
    public async Task NamesAndGstinsAreUnique_InactiveOnesAreFiltered_AndAnotherCompanyFindsNothing()
    {
        var admin = await AsAsync(AshaId);
        var first = await CreateAsync(admin, Suppliers, new { name = "Sample Traders", gstin = Gstin });

        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "sample traders", stateCode = "24" }), 409, "supplier-name-taken");
        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "Second", gstin = Gstin }), 409, "supplier-gstin-taken");
        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "No State" }), 400, "validation-failed");
        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "Bad State", stateCode = "55" }), 400, "validation-failed");
        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "Bad Terms", stateCode = "24", paymentTermsDays = 366 }), 400, "validation-failed");
        await ExpectProblemAsync(PostAsync(admin, Suppliers, new { name = "Bad Pin", stateCode = "24", address = new { pincode = "012345" } }), 400, "validation-failed");
        // Unregistered suppliers have no GSTIN, and several may exist.
        var local = await CreateAsync(admin, Suppliers, new { name = "Local Vendor", stateCode = "24" });
        var idle = await CreateAsync(admin, Suppliers, new { name = "Old Vendor", stateCode = "24", active = false });
        Assert.Equal((null, null, "Gujarat"), (Str(local, "gstin"), Str(local, "pan"), Str(local, "stateName")));

        Assert.Equal([IdOf(local), IdOf(idle), IdOf(first)], (await ItemsAsync(admin, Suppliers)).Select(IdOf));
        Assert.Equal([IdOf(local), IdOf(first)], (await ItemsAsync(admin, $"{Suppliers}?active=true")).Select(IdOf));
        Assert.Equal([IdOf(idle)], (await ItemsAsync(admin, $"{Suppliers}?active=false")).Select(IdOf));
        Assert.Equal([IdOf(first)], (await ItemsAsync(admin, $"{Suppliers}?q={Lower(Gstin[..6])}")).Select(IdOf));
        Assert.Equal([IdOf(local)], (await ItemsAsync(admin, $"{Suppliers}?q=LOCAL")).Select(IdOf));
        var page = await ExpectAsync(admin.GetAsync($"{Suppliers}?page=2&pageSize=2"), HttpStatusCode.OK);
        Assert.Equal((3L, IdOf(first), false), (page.GetProperty("totalCount").GetInt64(), IdOf(page.GetProperty("items")[0]), page.GetProperty("hasNextPage").GetBoolean()));

        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Suppliers}/{IdOf(local)}", new { name = "Local Vendor", gstin = Gstin, version = VersionOf(local) }), 409, "supplier-gstin-taken");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Suppliers}/{IdOf(local)}", new { name = "Old Vendor", stateCode = "24", version = VersionOf(local) }), 409, "supplier-name-taken");
        var off = await ExpectAsync(admin.PutAsJsonAsync($"{Suppliers}/{IdOf(local)}", new { name = "Local Vendor", stateCode = "27", active = false, version = VersionOf(local) }), HttpStatusCode.OK);
        Assert.Equal(("Maharashtra", false), (Str(off, "stateName"), off.GetProperty("active").GetBoolean()));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Suppliers}/{IdOf(local)}", new { name = "Local Vendor", stateCode = "27", version = VersionOf(local) }), 409, "conflict-version");

        var other = await AsAsync(ChitraId);
        await ExpectProblemAsync(other.GetAsync($"{Suppliers}/{IdOf(first)}"), 404, "not-found");
        await ExpectProblemAsync(other.PutAsJsonAsync($"{Suppliers}/{IdOf(first)}", new { name = "Taken over", stateCode = "24", version = VersionOf(first) }), 404, "not-found");
        // The same name and GSTIN are free in another company.
        await CreateAsync(other, Suppliers, new { name = "Sample Traders", gstin = Gstin });
        // Suppliers are deactivated, never deleted (OQ-30).
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await admin.DeleteAsync($"{Suppliers}/{IdOf(first)}")).StatusCode);
    }
}
