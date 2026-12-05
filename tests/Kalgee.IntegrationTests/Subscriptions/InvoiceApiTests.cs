using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Billing settings, subscription invoices, their PDF and the renewal invoice (TS-010 steps 1 to 5, REQ-011).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class InvoiceApiTests : BillingTestBase
{
    /// <summary>The subscription assigned on the test day ends on 2026-12-14.</summary>
    private const string FirstDay = "2026-11-15";

    private const string NextDay = "2026-12-15";

    public InvoiceApiTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task MissingBillingSettings_RefuseTheIssue_AndOnlyACompleteValidSectionIsSaved()
    {
        var platform = await AsAsync(SuperAdminId);
        await SubscribeAsync(platform, CompanyA);
        var empty = await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK);
        Assert.Equal(0, empty.GetProperty("version").GetInt64());
        Assert.All(empty.GetProperty("secrets").EnumerateArray(), s => Assert.False(s.GetProperty("configured").GetBoolean()));
        Assert.False(empty.TryGetProperty("billing", out _));

        await ExpectProblemAsync(IssueAsync(platform, CompanyA, FirstDay), 422, "billing-settings-missing");

        var invalid = new { legalName = "", gstin = "24TESTP0000T1ZZ", address = "", sac = "12", taxRate = 101, invoicePrefix = "toolong" };
        var refused = await ExpectAsync(platform.PutAsJsonAsync(Settings, new { billing = invalid, version = 0 }), HttpStatusCode.BadRequest);
        Assert.Equal(
            ["billing.address", "billing.gstin", "billing.invoicePrefix", "billing.legalName", "billing.sac", "billing.taxRate"],
            refused.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal));
        await ExpectProblemAsync(
            platform.PutAsJsonAsync(Settings, new { version = 0, secrets = new[] { new { name = "smtpPassword", value = "dummy-value" } } }),
            422,
            "secret-store-not-configured");
        await ExpectProblemAsync(platform.PutAsJsonAsync(Settings, new { version = 0, retentionDays = 29 }), 400, "validation-failed");
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains("dummy-value", StringComparison.Ordinal));

        var saved = await SaveBillingAsync(platform);
        Assert.Equal("KLG", saved.GetProperty("billing").GetProperty("invoicePrefix").GetString());
        await ExpectProblemAsync(platform.PutAsJsonAsync(Settings, new { billing = Billing(), version = 0 }), 409, "conflict-version");
        await ExpectProblemAsync((await AsAsync(AshaId)).GetAsync(Settings), 403, "forbidden");
        await ExpectAsync(IssueAsync(platform, CompanyA, FirstDay), HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task SameStateIsCgstAndSgst_OtherStateIsIgst_AndAnIssuedInvoiceNeverChanges()
    {
        var platform = await AsAsync(SuperAdminId);
        await SubscribeAsync(platform, CompanyA, price: 999.50m);
        await SubscribeAsync(platform, CompanyB, price: 999.50m);
        await SaveBillingAsync(platform, "24");

        var local = await IssuedAsync(platform, CompanyA, FirstDay);
        await SaveBillingAsync(platform, "27");
        var other = await IssuedAsync(platform, CompanyB, FirstDay);

        Assert.Equal(("KLG/2627/00001", "KLG/2627/00002"), (Text(local, "number"), Text(other, "number")));
        Assert.Equal((89.96m, 89.96m, 0m, 1179.42m), (Money(local, "cgst"), Money(local, "sgst"), Money(local, "igst"), Money(local, "total")));
        Assert.Equal((0m, 0m, 179.91m, 1179.41m), (Money(other, "cgst"), Money(other, "sgst"), Money(other, "igst"), Money(other, "total")));
        Assert.Equal(
            ("Alpha Foods", "24", "999999", "issued", FirstDay, "2026-12-14", FirstDay),
            (Text(local, "companyName"), Text(local, "placeOfSupply"), Text(local, "sac"), Text(local, "status"),
                Text(local, "periodStart"), Text(local, "periodEnd"), Text(local, "issueDate")));
        Assert.Equal((999.50m, 18m), (Money(local, "taxableValue"), Money(local, "taxRate")));
        Assert.Equal(JsonValueKind.Null, local.GetProperty("paidAt").ValueKind);
        var again = await ExpectAsync(platform.GetAsync($"{Invoices}/{local.GetProperty("id").GetGuid()}"), HttpStatusCode.OK);
        Assert.Equal(Text(local, "supplierGstin"), Text(again, "supplierGstin"));
        Assert.StartsWith("24", Text(again, "supplierGstin"), StringComparison.Ordinal);

        Assert.Equal(["KLG/2627/00002", "KLG/2627/00001"], await NumbersAsync(platform, string.Empty));
        Assert.Equal(["KLG/2627/00001"], await NumbersAsync(platform, $"?companyId={CompanyA}"));
        Assert.Equal(["KLG/2627/00002"], await NumbersAsync(platform, "?q=beta"));
        Assert.Equal(["KLG/2627/00001"], await NumbersAsync(platform, "?q=00001"));
        Assert.Empty(await NumbersAsync(platform, "?status=paid"));
        await ExpectProblemAsync(platform.GetAsync($"{Invoices}?status=open"), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task OnePeriodHasOneInvoice_EvenForParallelRequests_AndTheSeriesHasNoGap()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await ExpectProblemAsync(IssueAsync(platform, CompanyA, FirstDay), 422, "no-subscription");
        await ExpectProblemAsync(IssueAsync(platform, Guid.NewGuid(), FirstDay), 404, "not-found");
        await SubscribeAsync(platform, CompanyA);
        foreach (var outside in new[] { "2026-11-14", "2026-12-16" })
        {
            await ExpectProblemAsync(IssueAsync(platform, CompanyA, outside), 400, "validation-failed");
        }

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => IssueAsync(platform, CompanyA, FirstDay)));

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict],
            answers.Select(a => a.StatusCode).Order());
        await ExpectProblemAsync(IssueAsync(platform, CompanyA, FirstDay), 409, "invoice-exists");
        await IdempotencyAssertions.AssertCreateIsIdempotentAsync(
            platform,
            Invoices,
            () => JsonContent.Create(new { companyId = CompanyA, periodStart = NextDay }),
            async () => (await InvoiceRowsAsync(CompanyA)).Count);
        Assert.Contains("KLG/2627/00002", await NumbersAsync(platform, string.Empty));
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task APeriodThatOverlapsAnInvoice_IsRefused_AndRenewStillWorks()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        await IssuedAsync(platform, CompanyA, "2026-12-01");

        // One day later, one day earlier, and ending after the first invoiced day.
        foreach (var overlapping in new[] { "2026-12-02", "2026-11-30", FirstDay })
        {
            await ExpectProblemAsync(IssueAsync(platform, CompanyA, overlapping), 409, "invoice-exists");
        }

        // The renewed period (from 2026-12-15) is already partly invoiced.
        await ApplyAsync(platform, CompanyA, "renew");

        Assert.Single(await InvoiceRowsAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task ANewFinancialYear_StartsItsSeriesAtOne()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        await IssuedAsync(platform, CompanyA, FirstDay);

        // 2027-04-01.
        SetDay(137);
        var next = await IssuedAsync(await AsAsync(SuperAdminId), CompanyA, NextDay);

        Assert.Equal(("KLG/2728/00001", "2027-04-01"), (Text(next, "number"), Text(next, "issueDate")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task Pdf_HoldsTheNumberTheGstinsAndTheAmounts_AndACompanyReadsOnlyItsOwn()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA, price: 999.50m);
        var invoice = await IssuedAsync(platform, CompanyA, FirstDay);
        var id = invoice.GetProperty("id").GetGuid();
        var admin = await AsAsync(AshaId);
        var own = "/v1/company/subscription/invoices";

        using var response = await platform.GetAsync($"{Invoices}/{id}/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("KLG-2627-00001.pdf", response.Content.Headers.ContentDisposition?.FileName);
        var text = TextOf(await response.Content.ReadAsByteArrayAsync());
        foreach (var expected in new[]
        {
            "Tax Invoice", "KLG/2627/00001", Text(invoice, "supplierGstin"), Text(invoice, "recipientGstin"), "Alpha Foods",
            "Test Platform Private Limited", "999999", "999.50", "CGST at 9%", "SGST at 9%", "89.96", "1179.42",
        })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("IGST", text, StringComparison.Ordinal);
        var list = await ExpectAsync(admin.GetAsync(own), HttpStatusCode.OK);
        Assert.Equal(id, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var download = await admin.GetAsync($"{own}/{id}/pdf");
        Assert.Contains("KLG/2627/00001", TextOf(await download.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);
        var other = await AsAsync(ChitraId);
        await ExpectProblemAsync(other.GetAsync($"{own}/{id}/pdf"), 404, "not-found");
        Assert.Equal(0, (await ExpectAsync(other.GetAsync(own), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
        await ExpectProblemAsync((await AsAsync(BharatId)).GetAsync(own), 403, "forbidden");
        await ExpectProblemAsync(admin.GetAsync($"{Invoices}/{id}"), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task RenewalInvoiceJob_IssuesTheNextPeriodFromSevenDaysBeforeTheEnd_Once()
    {
        var platform = await AsAsync(SuperAdminId);
        // Ends on 2026-11-23, 8 days after the test day.
        await SubscribeAsync(platform, CompanyA, startDate: "2026-10-24");
        await SubscribeAsync(platform, CompanyB, startDate: "2026-10-24");
        await ApplyAsync(platform, CompanyB, "cancel");

        // Without billing settings the job does nothing and still succeeds.
        SetDay(1);
        await RunRenewalInvoiceJobAsync();
        Assert.Empty(await InvoiceRowsAsync(CompanyA));
        SetDay(0);
        await SaveBillingAsync(await AsAsync(SuperAdminId));
        await RunRenewalInvoiceJobAsync();
        Assert.Empty(await InvoiceRowsAsync(CompanyA));

        SetDay(1);
        await RunRenewalInvoiceJobAsync();
        await RunRenewalInvoiceJobAsync();

        var invoice = Assert.Single(await InvoiceRowsAsync(CompanyA));
        Assert.Equal((new DateOnly(2026, 11, 24), new DateOnly(2026, 12, 23)), (invoice.PeriodStart, invoice.PeriodEnd));
        Assert.Empty(await InvoiceRowsAsync(CompanyB));

        // The renewal of the invoiced period issues no second one.
        await ApplyAsync(await AsAsync(SuperAdminId), CompanyA, "renew");
        Assert.Single(await InvoiceRowsAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-129")]
    public async Task Renew_IssuesTheInvoiceOfTheRenewedPeriod_AndStillWorksWithoutBillingSettings()
    {
        var platform = await AsAsync(SuperAdminId);
        await SubscribeAsync(platform, CompanyA);
        await ApplyAsync(platform, CompanyA, "renew");
        Assert.Empty(await InvoiceRowsAsync(CompanyA));
        await SaveBillingAsync(platform);

        await ApplyAsync(platform, CompanyA, "renew");

        var invoice = Assert.Single(await InvoiceRowsAsync(CompanyA));
        Assert.Equal((new DateOnly(2027, 1, 15), new DateOnly(2027, 2, 14), 1180m), (invoice.PeriodStart, invoice.PeriodEnd, invoice.Total));
    }

    private static async Task<List<string>> NumbersAsync(HttpClient platform, string query) =>
        [.. (await ExpectAsync(platform.GetAsync(Invoices + query), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().Select(i => Text(i, "number"))];

    /// <summary>The words of every page, separated by single spaces.</summary>
    private static string TextOf(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join(' ', document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }
}
