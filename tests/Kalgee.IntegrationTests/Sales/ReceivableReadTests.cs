using System.Net;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>The customer ledger, the receivable ageing and the sales turnover (TS-032 steps 5 to 7). Test data only.</summary>
[Trait("Batch", "WB-2.2.3")]
public sealed class ReceivableReadTests : SalesTestBase
{
    public ReceivableReadTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    private const string Ageing = "/v1/receivables/ageing";
    private const string Turnover = "/v1/sales/turnover";

    private static (decimal NotDue, decimal D30, decimal D60, decimal D90, decimal Over, decimal Credit, decimal Net) Buckets(JsonElement row) =>
        (Dec(row, "notDue"), Dec(row, "days1To30"), Dec(row, "days31To60"), Dec(row, "days61To90"), Dec(row, "over90"), Dec(row, "unallocatedCredit"), Dec(row, "net"));

    [Fact]
    [Trait("Scenario", "BE-T-214")]
    public async Task Ageing_AndTheLedger_FollowTheDueDates_TheCancelledInvoicesAndTheAdvances()
    {
        SetDay(2026, 11, 5);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "AG-1", Held("B1", 500, sellingPrice: 100, mrp: 10000));
        var customer = IdOf(await CustomerAsync(admin, "Ageing Stores"));
        var soon = IdOf(await CustomerAsync(admin, "Zed Stores", termsDays: 30));
        var first = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 892.86m)));

        SetDay(2026, 12, 10);
        admin = await AsAsync(AshaId);
        var second = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 1785.71m)));

        SetDay(2026, 12, 20);
        admin = await AsAsync(AshaId);
        var notDue = await InvoicedAsync(admin, CreditBill(soon, Line(goods.ProductId, 1, rate: 2678.57m)));
        var voided = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 892.86m)));
        Assert.Equal((1000m, 2000m, 3000m), (Dec(first, "grandTotal"), Dec(second, "grandTotal"), Dec(notDue, "grandTotal")));
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(voided)}/cancel", new { reason = "Entered twice", version = VersionOf(voided) }, Guid.NewGuid()),
            HttpStatusCode.OK);
        await ReceivedAsync(admin, customer, 1000, "cash");

        // 10 and 45 days overdue: 1-30 and 31-60; the cancelled invoice and the advance are left out of the buckets.
        var ageing = await GetAsync(admin, Ageing);
        Assert.Equal("2026-12-20", Str(ageing, "asOf"));
        Assert.Equal((3000m, 2000m, 1000m, 0m, 0m, 1000m, 5000m), Buckets(ageing.GetProperty("totals")));
        Assert.Equal(JsonValueKind.Null, ageing.GetProperty("totals").GetProperty("customerId").ValueKind);
        var rows = ageing.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Ageing Stores", "Zed Stores"], rows.Select(r => Str(r, "customerName")));
        Assert.Equal((0m, 2000m, 1000m, 0m, 0m, 1000m, 2000m), Buckets(rows[0]));
        Assert.Equal((3000m, 0m, 0m, 0m, 0m, 0m, 3000m), Buckets(rows[1]));
        Assert.Equal((customer, soon), (rows[0].GetProperty("customerId").GetGuid(), rows[1].GetProperty("customerId").GetGuid()));

        var later = await GetAsync(admin, $"{Ageing}?asOf=2027-02-01");
        var laterRows = later.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal((0m, 0m, 2000m, 1000m, 0m, 1000m, 2000m), Buckets(laterRows[0]));
        Assert.Equal((0m, 3000m, 0m, 0m, 0m, 0m, 3000m), Buckets(laterRows[1]));
        var paged = await GetAsync(admin, $"{Ageing}?pageSize=1&page=2");
        Assert.Equal(("Zed Stores", 2L, true), (Str(Assert.Single(paged.GetProperty("items").EnumerateArray()), "customerName"), paged.GetProperty("totalCount").GetInt64(), !paged.GetProperty("hasNextPage").GetBoolean()));
        await RefusedAsync(admin.GetAsync($"{Ageing}?asOf=nonsense"), 400, "malformed-request");

        // The ledger of a range after the first invoice: it is in the opening balance; the cancelled invoice shows 0.
        var ledger = await GetAsync(admin, $"{Customers}/{customer}/ledger?fromDate=2026-12-01&toDate=2026-12-20");
        Assert.Equal(("Ageing Stores", 1000m, 2000m), (Str(ledger, "customerName"), Dec(ledger, "openingBalance"), Dec(ledger, "closingBalance")));
        var items = ledger.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            [("invoice", 2000m, 0m, 3000m, null), ("invoice", 0m, 0m, 3000m, "cancelled"), ("receipt", 0m, 1000m, 2000m, null)],
            items.Select(i => (Str(i, "documentType")!, Dec(i, "debit"), Dec(i, "credit"), Dec(i, "balance"), Str(i, "status"))).Select(t => (t.Item1, t.Item2, t.Item3, t.Item4, t.Item5)));
        Assert.Equal(("cash", Str(voided, "number")), (Str(items[2], "mode"), Str(items[1], "number")));
        var byDefault = await GetAsync(admin, $"{Customers}/{customer}/ledger");
        Assert.Equal((1000m, 2000m, 3), (Dec(byDefault, "openingBalance"), Dec(byDefault, "closingBalance"), byDefault.GetProperty("items").GetArrayLength()));
        var narrow = await GetAsync(admin, $"{Customers}/{customer}/ledger?fromDate=2026-11-01&toDate=2026-11-30&pageSize=1");
        Assert.Equal((0m, 1000m, 1L, false), (Dec(narrow, "openingBalance"), Dec(narrow, "closingBalance"), narrow.GetProperty("totalCount").GetInt64(), narrow.GetProperty("hasNextPage").GetBoolean()));

        await RefusedAsync(admin.GetAsync($"{Customers}/{customer}/ledger?fromDate=2025-12-01&toDate=2026-12-20"), 400, "validation-failed");
        await RefusedAsync(admin.GetAsync($"{Customers}/{customer}/ledger?fromDate=2026-12-20&toDate=2026-12-01"), 400, "validation-failed");
        await RefusedAsync(admin.GetAsync($"{Customers}/{Guid.NewGuid()}/ledger"), 404, "not-found");

        var stranger = await AsAsync(ChitraId);
        await RefusedAsync(stranger.GetAsync($"{Customers}/{customer}/ledger"), 404, "not-found");
        var strangerAgeing = await GetAsync(stranger, Ageing);
        Assert.Equal((0, 0m), (strangerAgeing.GetProperty("items").GetArrayLength(), Dec(strangerAgeing.GetProperty("totals"), "net")));
        var sales = await StaffWithAsync("sales_invoices:view", "sales_invoices:create");
        await RefusedAsync(sales.GetAsync($"{Customers}/{customer}/ledger"), 403, "forbidden");
        await RefusedAsync(sales.GetAsync(Ageing), 403, "forbidden");
        var viewer = await StaffWithAsync("customer_receipts:view");
        await ExpectAsync(viewer.GetAsync($"{Customers}/{customer}/ledger"), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync(Ageing), HttpStatusCode.OK);
    }

    [Fact]
    [Trait("Scenario", "BE-T-214")]
    public async Task AgeingAsOfAPastDay_IsTheStateOfThatDay_NotOfToday()
    {
        SetDay(2026, 11, 1);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "AO-1", Held("B1", 500, sellingPrice: 100, mrp: 10000));
        var customer = IdOf(await CustomerAsync(admin, "Past Stores"));
        var first = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 892.86m)));

        SetDay(2026, 11, 20);
        admin = await AsAsync(AshaId);
        await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 1785.71m)));

        SetDay(2026, 12, 5);
        admin = await AsAsync(AshaId);
        await ReceivedAsync(admin, customer, 400, "cash", (IdOf(first), 400m));
        await ReceivedAsync(admin, customer, 300, "upi");

        // Today: 600 (34 days late) and 2,000 (15 days late) owed, 300 advance.
        Assert.Equal((0m, 2000m, 600m, 0m, 0m, 300m, 2300m), Buckets((await GetAsync(admin, $"{Ageing}?asOf=2026-12-05")).GetProperty("totals")));
        // Mid November: only the first invoice existed, nothing was paid yet, 1,000 due on 1 Nov, so 9 days late.
        var november = (await GetAsync(admin, $"{Ageing}?asOf=2026-11-10")).GetProperty("totals");
        Assert.Equal((0m, 1000m, 0m, 0m, 0m, 0m, 1000m), Buckets(november));
        var later = (await GetAsync(admin, $"{Ageing}?asOf=2026-11-30")).GetProperty("totals");
        Assert.Equal(1000m + 2000m, Dec(later, "net"));
        // Before any invoice: nothing.
        Assert.Equal(0, (await GetAsync(admin, $"{Ageing}?asOf=2026-10-01")).GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Scenario", "BE-T-215")]
    public async Task Turnover_AddsTheIssuedInvoicesOfTheFinancialYear_WithoutGst_ByTypeAndMonth()
    {
        SetDay(2026, 3, 20);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "TO-1", Held("B1", 500, sellingPrice: 100, mrp: 100000));
        var business = IdOf(await CustomerAsync(admin, "Business Stores", gstin: Gstin("24")));
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1, rate: 3000)));

        SetDay(2026, 4, 10);
        admin = await AsAsync(AshaId);
        // 9,500 of goods and 500 of freight: 10,000 taxable, B2B.
        var b2b = await InvoicedAsync(
            admin, With(CreditBill(business, Line(goods.ProductId, 1, rate: 9500)), "charges", new[] { new { label = "Freight", amount = 500, igstRate = 0 } }));
        Assert.Equal("b2b", Str(b2b, "invoiceType"));

        SetDay(2026, 5, 12);
        admin = await AsAsync(AshaId);
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1, rate: 5000)));
        var voided = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1, rate: 2000)));
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(voided)}/cancel", new { reason = "Wrong item", version = VersionOf(voided) }, Guid.NewGuid()),
            HttpStatusCode.OK);

        var turnover = await GetAsync(admin, Turnover);
        Assert.Equal("2627", Str(turnover, "financialYear"));
        Assert.Equal((10000m, 5000m, 15000m), Amounts(turnover.GetProperty("invoices")));
        Assert.Equal((0m, 0m, 0m), Amounts(turnover.GetProperty("creditNotes")));
        Assert.Equal((10000m, 5000m, 15000m), Amounts(turnover.GetProperty("net")));
        var months = turnover.GetProperty("months").EnumerateArray().ToList();
        Assert.Equal(["2026-04", "2026-05"], months.Select(m => Str(m, "month")));
        Assert.Equal([(10000m, 0m, 10000m), (0m, 5000m, 5000m)], months.Select(m => Amounts(m.GetProperty("net"))));

        Assert.Equal((0m, 3000m, 3000m), Amounts((await GetAsync(admin, $"{Turnover}?financialYear=2526")).GetProperty("net")));
        Assert.Equal((0m, 0m, 0m), Amounts((await GetAsync(admin, $"{Turnover}?financialYear=2728")).GetProperty("net")));
        foreach (var bad in new[] { "2628", "26-27", "abcd", "262" })
        {
            await RefusedAsync(admin.GetAsync($"{Turnover}?financialYear={bad}"), 400, "validation-failed");
        }

        Assert.Equal("2627", Str(await GetAsync(await AsAsync(AshaId), Turnover), "financialYear"));
        var stranger = await GetAsync(await AsAsync(ChitraId), Turnover);
        Assert.Equal((0m, 0m, 0m), Amounts(stranger.GetProperty("net")));
        Assert.Equal(0, stranger.GetProperty("months").GetArrayLength());
        await RefusedAsync((await StaffWithAsync("customer_receipts:view")).GetAsync(Turnover), 403, "forbidden");
        await ExpectAsync((await StaffWithAsync("sales_invoices:view")).GetAsync(Turnover), HttpStatusCode.OK);
    }

    private static (decimal B2b, decimal B2c, decimal Total) Amounts(JsonElement amounts) => (Dec(amounts, "b2b"), Dec(amounts, "b2c"), Dec(amounts, "total"));
}
