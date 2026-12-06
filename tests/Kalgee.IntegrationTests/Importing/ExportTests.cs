using System.Globalization;
using System.Net;

using Kalgee.Application.Masters.Imports;
using Kalgee.Infrastructure.Spreadsheets;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Importing;

/// <summary>A master as a file (TS-015 step 8, SEC-BE-014). Test data only.</summary>
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-102")]
public sealed class ExportTests : ImportTestBase
{
    public ExportTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task SuppliersExportInTheTemplateColumns_SafeForASpreadsheet_AndImportAgainUnchanged()
    {
        var admin = await AsAsync(AshaId);
        await CreateAsync(admin, "/v1/suppliers", new { name = "=1+1", stateCode = "24", phone = "+919800000001" });
        await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Traders", gstin = TestCompanies.Gstin("27", "SUPPL0001A"), paymentTermsDays = 30 });
        await CreateAsync(admin, "/v1/suppliers", new { name = "Old Vendor", stateCode = "24", active = false });
        await CreateAsync(await AsAsync(ChitraId), "/v1/suppliers", new { name = "Other Company Vendor", stateCode = "24" });
        var day = Factory.Clock.UtcNow.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        foreach (var format in new[] { "xlsx", "csv" })
        {
            using var response = await admin.GetAsync($"/v1/exports/suppliers?format={format}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var name = response.Content.Headers.ContentDisposition!.FileName!.Trim('"');
            Assert.Equal($"suppliers-{day}.{format}", name);
            Assert.True(response.Headers.CacheControl!.NoStore);
            var content = await response.Content.ReadAsByteArrayAsync();

            var sheet = new SpreadsheetReader().Read(name, content, 100);

            Assert.Equal(SupplierImportDefinition.ColumnList.Select(c => c.Key), sheet.Header);
            Assert.Equal(["'=1+1", "Old Vendor", "Sample Traders"], sheet.Rows.Select(r => r.Cells[0].Text));
            Assert.All(sheet.Rows.SelectMany(r => r.Cells), c => Assert.False(c.IsFormula));
            Assert.Equal("'+919800000001", sheet.Rows[0].Cells[4].Text);

            var job = await JobAsync(admin, IdOf(await ExpectAsync(SendFileAsync(admin, "suppliers", content, name), HttpStatusCode.Created)));
            Assert.Equal((3, 3, 0), Counts(job));
            Assert.Equal((0, 0, 3), Results(await ImportAsync(admin, job)));
        }

        var found = await admin.GetStringAsync("/v1/exports/suppliers?format=csv&q=traders");
        Assert.Contains("Sample Traders", found, StringComparison.Ordinal);
        Assert.DoesNotContain("Old Vendor", found, StringComparison.Ordinal);
        var events = (await AuditRowsAsync()).Where(a => a.Action == "data-export").ToList();
        Assert.Equal(3, events.Count);
        Assert.All(events, a => Assert.Equal((AshaId, CompanyA), (a.ActorUserId, a.CompanyId)));
        Assert.Contains("suppliers xlsx, 3 rows", events[0].Changes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("categories")]
    [InlineData("brands")]
    [InlineData("units")]
    public async Task EveryMasterExportImportsAgain(string entity)
    {
        var admin = await AsAsync(AshaId);
        var tools = IdOf(await CreateAsync(admin, "/v1/categories", new { name = "Tools", profileCode = "other" }));
        await CreateAsync(admin, "/v1/categories", new { name = "Drills", profileCode = "other", parentId = tools });
        await CreateAsync(admin, "/v1/brands", new { name = "@Sample" });
        var pcs = IdOf(await CreateAsync(admin, "/v1/units", new { code = "pcs", name = "Pieces", decimals = 0 }));
        var box = IdOf(await CreateAsync(admin, "/v1/units", new { code = "box", name = "Box", decimals = 0 }));
        await CreateAsync(admin, "/v1/unit-conversions", new { fromUnitId = box, toUnitId = pcs, factor = 12 });

        var content = await admin.GetByteArrayAsync($"/v1/exports/{entity}");
        var job = await JobAsync(admin, IdOf(await ExpectAsync(SendFileAsync(admin, entity, content, entity + ".xlsx"), HttpStatusCode.Created)));

        var rows = entity == "brands" ? 1 : 2;
        Assert.Equal((rows, rows, 0), Counts(job));
        Assert.Equal((0, 0, rows), Results(await ImportAsync(admin, job)));
    }

    [Fact]
    public async Task MoreThanFiftyThousandRows_AreRefused_AndTheExportRightIsNeeded()
    {
        var admin = await AsAsync(AshaId);
        await Factory.ExecuteAsOwnerAsync(
            $"""
            insert into suppliers (id, company_id, name, state_code, payment_terms_days, active, created_at, updated_at)
            select gen_random_uuid(), '{CompanyA}', 'Bulk ' || i, '24', 0, true, now(), now() from generate_series(1, 50001) i
            """);

        await ExpectProblemAsync(admin.GetAsync("/v1/exports/suppliers"), 422, "export-too-large");

        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "View Only", await AddRoleAsync(CompanyA, "Viewer", "suppliers:view", "brands:export")));
        await ExpectProblemAsync(viewer.GetAsync("/v1/exports/suppliers"), 403, "forbidden");
        await ExpectAsync(viewer.GetAsync("/v1/exports/orders"), HttpStatusCode.NotFound); // products became an entity in WB-1.4.1
        using var brands = await viewer.GetAsync("/v1/exports/brands?format=csv");
        Assert.Equal(HttpStatusCode.OK, brands.StatusCode);
        await ExpectProblemAsync(admin.GetAsync("/v1/exports/suppliers?format=pdf"), 400, "validation-failed");
    }
}
