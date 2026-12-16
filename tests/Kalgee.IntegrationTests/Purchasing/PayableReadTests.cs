using System.Net;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>The bill PDF, the supplier ledger and the payable ageing (TS-028 steps 5 to 7). Test data only.</summary>
[Trait("Batch", "WB-2.1.4")]
public sealed class PayableReadTests : PayablesTestBase
{
    public PayableReadTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-192")]
    public async Task TheBillPdf_ShowsTheStoredFigures_PerSupply_AsAnAttachment()
    {
        var admin = await AsAsync(AshaId);
        var local = await SupplierAsync(admin, "24", "Local Mills", gstin: TestCompanies.Gstin("24", "LOCAL0002B"));
        var remote = await SupplierAsync(admin, "27", "Remote Mills", gstin: TestCompanies.Gstin("27", "REMOT0003C"));
        var material = await RawMaterialAsync(admin);

        var intra = await BilledAsync(
            admin,
            new
            {
                supplierId = local,
                supplierBillNumber = "L-1",
                billDate = Today,
                freight = 100,
                freightIgstRate = 18,
                roundOff = 0.4m,
                lines = new[] { new { stockItemId = material, quantity = 10, rate = 100, igstRate = 12 } },
            });
        var inter = await BilledAsync(
            admin,
            Direct(remote, "R-1", null, new { stockItemId = material, quantity = 5, rate = 20, igstRate = 18 }));

        using (var response = await admin.GetAsync($"{Bills}/{IdOf(intra)}/pdf"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(("attachment", "PB-2627-00001.pdf"), (response.Content.Headers.ContentDisposition?.DispositionType, response.Content.Headers.ContentDisposition?.FileName?.Trim('"')));
            var text = TextOf(await response.Content.ReadAsByteArrayAsync());
            Assert.Contains("PB/2627/00001", text, StringComparison.Ordinal);
            Assert.Contains("L-1", text, StringComparison.Ordinal);
            Assert.Contains(TestCompanies.Gstin("24", "LOCAL0002B"), text, StringComparison.Ordinal);
            Assert.Contains("CGST + SGST", text, StringComparison.Ordinal);
            Assert.DoesNotContain("IGST", text, StringComparison.Ordinal);
            // 10 x 100 at 12 percent: 60 and 60; freight 100 at 18 percent: 9 and 9; round-off 0.40.
            Assert.Contains("6% 60.00 + 6% 60.00", text, StringComparison.Ordinal);
            Assert.Contains("1000.00", text, StringComparison.Ordinal);
            Assert.Contains("1238.40", text, StringComparison.Ordinal);
            Assert.Contains("Rupees One Thousand Two Hundred Thirty Eight and Forty Paise Only", text, StringComparison.Ordinal);
        }

        using (var response = await admin.GetAsync($"{Bills}/{IdOf(inter)}/pdf"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("PB-2627-00002.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            var text = TextOf(await response.Content.ReadAsByteArrayAsync());
            Assert.Contains(TestCompanies.Gstin("27", "REMOT0003C"), text, StringComparison.Ordinal);
            Assert.Contains("18% 18.00", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CGST", text, StringComparison.Ordinal);
            Assert.Contains("118.00", text, StringComparison.Ordinal);
            Assert.Contains("Rupees One Hundred Eighteen Only", text, StringComparison.Ordinal);
        }

        // What was paid shows on the printed bill.
        await PaidAsync(admin, remote, 50, (IdOf(inter), 50));
        using (var response = await admin.GetAsync($"{Bills}/{IdOf(inter)}/pdf"))
        {
            Assert.Contains("68.00", TextOf(await response.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);
        }

        var viewer = await StaffWithAsync("purchase_bills:view");
        using (var allowed = await viewer.GetAsync($"{Bills}/{IdOf(intra)}/pdf"))
        {
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var other = await StaffWithAsync("purchase_returns:view");
        using (var refused = await other.GetAsync($"{Bills}/{IdOf(intra)}/pdf"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        var stranger = await AsAsync(ChitraId);
        await ExpectProblemAsync(stranger.GetAsync($"{Bills}/{IdOf(intra)}/pdf"), 404, "not-found");
        await ExpectProblemAsync(admin.GetAsync($"{Bills}/{Guid.NewGuid()}/pdf"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-193")]
    public async Task TheLedger_StartsWithTheBalanceBeforeTheRange_AndRunsWithinPagesAndLimits()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        await BillAsync(admin, supplier, "OLD-1", material, 10, 100, billDate: DaysAgo(60));
        await BillAsync(admin, supplier, "NEW-1", material, 5, 100);
        await PaidAsync(admin, supplier, 300);
        var path = $"/v1/suppliers/{supplier}/ledger?fromDate={DaysAgo(30)}&toDate={Today}";

        var ledger = await GetAsync(admin, path);

        Assert.Equal((1000m, 1200m, 2L), (Dec(ledger, "openingBalance"), Dec(ledger, "closingBalance"), ledger.GetProperty("totalCount").GetInt64()));
        Assert.Equal(["bill", "payment"], ledger.GetProperty("items").EnumerateArray().Select(i => Str(i, "documentType")));
        Assert.Equal([1500m, 1200m], ledger.GetProperty("items").EnumerateArray().Select(i => Dec(i, "balance")));
        Assert.Equal("NEW-1", Str(ledger.GetProperty("items")[0], "reference"));

        // The second page keeps the running balance of the first.
        var second = await GetAsync(admin, path + "&pageSize=1&page=2");
        Assert.Equal((1200m, 1200m, false), (Dec(second.GetProperty("items")[0], "balance"), Dec(second, "closingBalance"), second.GetProperty("hasNextPage").GetBoolean()));
        Assert.True((await GetAsync(admin, path + "&pageSize=1")).GetProperty("hasNextPage").GetBoolean());

        // A range from the first bill on holds all three; before it, nothing is owed yet.
        var wide = await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger?fromDate={DaysAgo(90)}&toDate={Today}");
        Assert.Equal((0m, 1200m, 3L), (Dec(wide, "openingBalance"), Dec(wide, "closingBalance"), wide.GetProperty("totalCount").GetInt64()));
        var early = await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger?fromDate={DaysAgo(100)}&toDate={DaysAgo(70)}");
        Assert.Equal((0m, 0m, 0L), (Dec(early, "openingBalance"), Dec(early, "closingBalance"), early.GetProperty("totalCount").GetInt64()));

        // 366 days are allowed, 367 are not; a range that ends before it starts is refused.
        await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger?fromDate={DaysAgo(365)}&toDate={Today}");
        await ExpectInvalidAsync(admin.GetAsync($"/v1/suppliers/{supplier}/ledger?fromDate={DaysAgo(366)}&toDate={Today}"), "fromDate");
        await ExpectInvalidAsync(admin.GetAsync($"/v1/suppliers/{supplier}/ledger?fromDate={Today}&toDate={DaysAgo(1)}"), "fromDate");

        var stranger = await AsAsync(ChitraId);
        await ExpectProblemAsync(stranger.GetAsync(path), 404, "not-found");
        var nobody = await StaffWithAsync("purchase_bills:view", "purchase_returns:view");
        foreach (var refused in new[] { await nobody.GetAsync(path), await nobody.GetAsync("/v1/payables/ageing") })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-193")]
    public async Task TheAgeing_PutsEachOpenBillInItsBucket_OnTheDayAskedFor()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin, termsDays: 30);
        var second = await SupplierAsync(admin, name: "Zeta Mills");
        var material = await RawMaterialAsync(admin);
        // Due 5 days from the day asked for, then 10, 45, 75 and 120 days past due.
        var days = new[] { -5, 10, 45, 75, 120 };
        for (var i = 0; i < days.Length; i++)
        {
            await BillAsync(admin, supplier, $"A-{i}", material, 1, (i + 1) * 100, billDate: DaysAgo(30 + days[i]));
        }

        await PaidAsync(admin, supplier, 1000);
        await BillAsync(admin, second, "Z-1", material, 1, 70);

        var ageing = await GetAsync(admin, $"/v1/payables/ageing?asOf={Today}");

        var rows = ageing.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Sample Mills", "Zeta Mills"], rows.Select(r => Str(r, "supplierName")));
        Assert.Equal((100m, 200m, 300m, 400m, 500m, 1000m, 500m), Buckets(rows[0]));
        // The second supplier's bill is due on the day it was billed: not due yet.
        Assert.Equal((70m, 0m, 0m, 0m, 0m, 0m, 70m), Buckets(rows[1]));
        Assert.Equal((170m, 200m, 300m, 400m, 500m, 1000m, 570m), Buckets(ageing.GetProperty("totals")));
        Assert.Equal((Today, 2L), (Str(ageing, "asOf"), ageing.GetProperty("totalCount").GetInt64()));

        // 30 days later every bucket has moved up one.
        var later = await GetAsync(admin, $"/v1/payables/ageing?asOf={DaysAgo(-30)}");
        Assert.Equal((0m, 100m, 200m, 300m, 900m, 1000m, 500m), Buckets(later.GetProperty("items")[0]));

        var paged = await GetAsync(admin, "/v1/payables/ageing?pageSize=1&page=2");
        Assert.Equal(["Zeta Mills"], paged.GetProperty("items").EnumerateArray().Select(r => Str(r, "supplierName")));
        Assert.Equal(570m, Dec(paged.GetProperty("totals"), "net"));
        Assert.False(paged.GetProperty("hasNextPage").GetBoolean());

        // A debit note on a paid bill is credit, not a negative bill.
        var third = await SupplierAsync(admin, name: "Alpha Mills");
        var paid = await BillAsync(admin, third, "P-1", material, 10, 100);
        await PaidAsync(admin, third, 1000, (IdOf(paid), 1000));
        await ExpectAsync(ReturnAsync(admin, paid, 2), HttpStatusCode.Created);
        var withCredit = await GetAsync(admin, $"/v1/payables/ageing?asOf={Today}");
        Assert.Equal(("Alpha Mills", 0m, 200m, -200m), (
            Str(withCredit.GetProperty("items")[0], "supplierName"), Dec(withCredit.GetProperty("items")[0], "notDue"),
            Dec(withCredit.GetProperty("items")[0], "unallocatedCredit"), Dec(withCredit.GetProperty("items")[0], "net")));

        var stranger = await AsAsync(ChitraId);
        var theirs = await GetAsync(stranger, "/v1/payables/ageing");
        Assert.Equal((0L, 0m), (theirs.GetProperty("totalCount").GetInt64(), Dec(theirs.GetProperty("totals"), "net")));
        using var bad = await admin.GetAsync("/v1/payables/ageing?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    private static (decimal NotDue, decimal D1, decimal D31, decimal D61, decimal Over90, decimal Credit, decimal Net) Buckets(JsonElement row) => (
        Dec(row, "notDue"), Dec(row, "days1To30"), Dec(row, "days31To60"), Dec(row, "days61To90"), Dec(row, "over90"), Dec(row, "unallocatedCredit"), Dec(row, "net"));

    /// <summary>The words of every page, one space between them, so that a table cell reads as its text.</summary>
    private static string TextOf(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }
}
