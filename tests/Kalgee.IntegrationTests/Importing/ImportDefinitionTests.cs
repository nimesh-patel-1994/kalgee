using System.Net;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Importing;

/// <summary>The four definitions and the rules of their masters (TS-015 steps 1 and 5 to 7). Test data only.</summary>
[Trait("Batch", "WB-1.3.3")]
public sealed class ImportDefinitionTests : ImportTestBase
{
    private const string UnitHeader = "code,name,decimals,convertsTo,factor";

    public ImportDefinitionTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-101")]
    public async Task AnUnknownBaseUnitFailsItsRowOnly_AndASecondConfirmImportsNothingTwice()
    {
        var admin = await AsAsync(AshaId);

        // The base of the box is defined later in the file.
        var job = await UploadFileAsync(admin, "units", UnitHeader, "box,Box,0,pcs,12", "pcs,Pieces,0,,", "bag,Bag,0,sack,5");

        Assert.Equal(("previewed", (3, 2, 1)), (Status(job), Counts(job)));
        var rows = await RowsAsync(admin, job);
        Assert.Equal(["valid", "valid", "invalid"], rows.Select(r => Str(r, "status")));
        Assert.Equal([("unknown-unit", "convertsTo")], ErrorsOf(rows[2]));
        Assert.Empty(await ItemsAsync(admin, "/v1/units"));

        var key = Guid.NewGuid().ToString();
        await ExpectAsync(ConfirmAsync(admin, job, key), HttpStatusCode.Accepted);
        // The same key replays the stored answer; another key finds the work done.
        await ExpectAsync(ConfirmAsync(admin, job, key), HttpStatusCode.Accepted);
        var again = await ExpectAsync(ConfirmAsync(admin, job), HttpStatusCode.OK);

        Assert.Equal((IdOf(job), "completed", 2, (2, 0, 0)), (IdOf(again), Status(again), again.GetProperty("importedRows").GetInt32(), Results(again)));
        Assert.Equal(["imported", "imported", "skipped"], (await RowsAsync(admin, job)).Select(r => Str(r, "status")));
        Assert.Equal(["box", "pcs"], (await ItemsAsync(admin, "/v1/units")).Select(u => Str(u, "code")));
        Assert.Single(await ItemsAsync(admin, "/v1/unit-conversions"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-103")]
    public async Task Categories_AreCreatedOrUpdated_UnderOwnAndGlobalParents()
    {
        var platform = await AsAsync(SuperAdminId);
        await CreateAsync(platform, "/v1/platform/global-categories", new { name = "Food", profileCode = "food" });
        var admin = await AsAsync(AshaId);
        var tools = await CreateAsync(admin, "/v1/categories", new { name = "Tools", profileCode = "other" });

        var job = await UploadFileAsync(
            admin, "categories", "name,parent,profile",
            "TOOLS,,packaged", "Drills,tools,", "Spices,food,", "Garden,,other", "Hoses,Garden,", "Hammers,Nowhere,", "Misc,,", "Bits,Drills,");

        var rows = await RowsAsync(admin, job);
        Assert.Equal(["update", "create", "create", "create", "create"], rows.Take(5).Select(r => Str(r, "action")));
        Assert.Equal([("invalid-parent", "parent")], ErrorsOf(rows[5]));
        Assert.Equal([("required", "profile")], ErrorsOf(rows[6]));
        // A sub-category is no parent, even one of the same file.
        Assert.Equal([("invalid-parent", "parent")], ErrorsOf(rows[7]));

        var done = await ImportAsync(admin, job);

        Assert.Equal(("completed", (4, 1, 0)), (Status(done), Results(done)));
        Assert.Equal("TOOLS:packaged", await ScalarAsync($"select name || ':' || profile_code from categories where id = '{IdOf(tools)}'"));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from categories where name = 'Spices' and global_parent_id is not null and profile_code = 'food'"));
        Assert.Equal("5", await ScalarAsync("select count(*)::text from categories"));
        var imported = (await AuditRowsAsync()).Where(a => a.TraceId == $"import:{IdOf(job):N}").ToList();
        Assert.Equal(5, imported.Count(a => a.EntityId != IdOf(job)));
        Assert.All(imported, a => Assert.Equal((AshaId, CompanyA), (a.ActorUserId, a.CompanyId)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-103")]
    public async Task BrandsAndUnits_AreMatchedByNameAndCode()
    {
        var admin = await AsAsync(AshaId);
        var brand = await CreateAsync(admin, "/v1/brands", new { name = "Sample Brand" });
        await CreateAsync(admin, "/v1/units", new { code = "kg", name = "Kilo", decimals = 3 });

        var brands = await UploadFileAsync(admin, "brands", "name", "SAMPLE BRAND", "New Brand", "new brand");

        var brandRows = await RowsAsync(admin, brands);
        Assert.Equal(["update", "create", null], brandRows.Select(r => Str(r, "action")));
        Assert.Equal([("duplicate-in-file", null)], ErrorsOf(brandRows[2]));
        Assert.Equal((1, 1, 0), Results(await ImportAsync(admin, brands)));
        Assert.Equal("SAMPLE BRAND", await ScalarAsync($"select name from brands where id = '{IdOf(brand)}'"));

        var units = await UploadFileAsync(admin, "units", UnitHeader, "KG,Kilogram,3,,", "g,Gram,0,KG,0.001", "mg,Milligram,0,g,", "t,Tonne,3,t,1000", "x,Wrong,9,,");

        var unitRows = await RowsAsync(admin, units);
        Assert.Equal([("invalid-value", "factor")], ErrorsOf(unitRows[2]));
        Assert.Equal([("invalid-conversion", "convertsTo")], ErrorsOf(unitRows[3]));
        Assert.Equal([("invalid-value", "decimals")], ErrorsOf(unitRows[4]));
        Assert.Equal((1, 1, 0), Results(await ImportAsync(admin, units)));

        // A changed factor is an update, the same file again changes nothing.
        var changed = await UploadFileAsync(admin, "units", UnitHeader, "g,Gram,0,kg,0.002");
        Assert.Equal((0, 1, 0), Results(await ImportAsync(admin, changed)));
        var same = await UploadFileAsync(admin, "units", UnitHeader, "g,Gram,0,kg,0.002");
        Assert.Equal((0, 0, 1), Results(await ImportAsync(admin, same)));
        Assert.Equal(0.002m, Assert.Single(await ItemsAsync(admin, "/v1/unit-conversions")).GetProperty("factor").GetDecimal());
    }

    [Fact]
    [Trait("Scenario", "BE-T-103")]
    public async Task Suppliers_AreMatchedByGstinElseName_UnderTheRulesOfTheMaster()
    {
        var admin = await AsAsync(AshaId);
        var gstin = TestCompanies.Gstin("27", "SUPPL0001A");
        var second = TestCompanies.Gstin("24", "SUPPL0002B");
        var wrong = second[..14] + (second[14] == 'A' ? 'B' : 'A');
        var registered = await CreateAsync(admin, "/v1/suppliers", new { name = "Old Name", gstin, phone = "+919800000001", paymentTermsDays = 30 });
        var local = await CreateAsync(admin, "/v1/suppliers", new { name = "Local Vendor", stateCode = "24" });

        var job = await UploadFileAsync(
            admin, "suppliers", "name,gstin,stateCode,city,paymentTermsDays,active",
            $"New Name,{gstin},,Test City,,", "local vendor,,24,,,", $"Fresh Supplier,{second},,,15,no",
            $"Copy Of Fresh,{second},,,,", $"Local Vendor,{TestCompanies.Gstin("29", "SUPPL0003C")},,,,", $"Broken,{wrong},,,,", "No State,,,,,", "Bad Terms,,24,,soon,maybe");

        var rows = await RowsAsync(admin, job);
        // "local vendor" differs from the saved name in its letters only: an update of the name.
        Assert.Equal(["update", "update", "create"], rows.Take(3).Select(r => Str(r, "action")));
        Assert.Equal([("duplicate-in-file", null)], ErrorsOf(rows[3]));
        Assert.Equal([("supplier-name-taken", "name")], ErrorsOf(rows[4]));
        Assert.Equal([("invalid-gstin", "gstin")], ErrorsOf(rows[5]));
        Assert.Equal([("invalid-value", "stateCode")], ErrorsOf(rows[6]));
        Assert.Equal([("invalid-value", "paymentTermsDays")], ErrorsOf(rows[7]));

        Assert.Equal((1, 2, 0), Results(await ImportAsync(admin, job)));

        var read = await ExpectAsync(admin.GetAsync($"/v1/suppliers/{IdOf(registered)}"), HttpStatusCode.OK);
        // A column the file leaves out keeps its value, as does an empty paymentTermsDays.
        Assert.Equal(("New Name", "+919800000001", 30), (Str(read, "name"), Str(read, "phone"), read.GetProperty("paymentTermsDays").GetInt32()));
        Assert.Equal("local vendor", await ScalarAsync($"select name from suppliers where id = '{IdOf(local)}'"));
        Assert.Equal("15:false:24", await ScalarAsync("select payment_terms_days || ':' || active || ':' || state_code from suppliers where name = 'Fresh Supplier'"));
        Assert.Equal("3", await ScalarAsync("select count(*)::text from suppliers"));
    }
}
