using System.Net;

using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>The B2B and B2C tax summary and the six-digit HSN check (TS-033 steps 4 and 5). Test data only.</summary>
[Trait("Batch", "WB-2.2.4")]
public sealed class TaxSummaryTests : ReturnsTestBase
{
    public TaxSummaryTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-223")]
    public async Task TheSummary_SplitsB2BFromB2C_TakesTheCreditNotesOff_AndCountsTheCancelledOnes()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "TS-1", Held("B1", 100));
        var customer = IdOf(await BusinessAsync(admin));
        for (var n = 0; n < 2; n++)
        {
            await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10)));
        }

        var third = default(System.Text.Json.JsonElement);
        for (var n = 0; n < 3; n++)
        {
            third = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 2)));
        }

        await ReturnedAsync(admin, third, 1);
        var cancelled = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        await ExpectAsync(SendWithKeyAsync(admin, $"{Invoices}/{IdOf(cancelled)}/cancel", new { reason = "Entered twice", version = VersionOf(cancelled) }, Guid.NewGuid()), HttpStatusCode.OK);

        var summary = await GetAsync(admin, $"{TaxSummary}?fromDate=2026-11-01&toDate=2026-11-30");

        var rows = summary.GetProperty("rows").EnumerateArray().ToDictionary(r => Str(r, "invoiceType")!);
        Assert.Equal(["b2b", "b2c"], rows.Keys);
        var b2b = rows["b2b"];
        Assert.Equal(2, b2b.GetProperty("invoices").GetProperty("count").GetInt32());
        Assert.Equal((2000m, 240m, 2240m), (Dec(b2b.GetProperty("invoices"), "taxable"), Dec(b2b.GetProperty("invoices"), "cgst") + Dec(b2b.GetProperty("invoices"), "sgst") + Dec(b2b.GetProperty("invoices"), "igst"), Dec(b2b.GetProperty("invoices"), "total")));
        Assert.Equal(0m, Dec(b2b.GetProperty("creditNotes"), "taxable"));
        var b2c = rows["b2c"];
        Assert.Equal((3, 600m, 672m), (b2c.GetProperty("invoices").GetProperty("count").GetInt32(), Dec(b2c.GetProperty("invoices"), "taxable"), Dec(b2c.GetProperty("invoices"), "total")));
        Assert.Equal((1, 100m, 112m), (b2c.GetProperty("creditNotes").GetProperty("count").GetInt32(), Dec(b2c.GetProperty("creditNotes"), "taxable"), Dec(b2c.GetProperty("creditNotes"), "total")));
        Assert.Equal((500m, 560m), (Dec(b2c.GetProperty("net"), "taxable"), Dec(b2c.GetProperty("net"), "total")));
        Assert.Equal((2500m, 2800m), (Dec(summary.GetProperty("total"), "taxable"), Dec(summary.GetProperty("total"), "total")));
        Assert.Equal(1, summary.GetProperty("cancelledCount").GetInt32());
        // The net is money only: a count of invoices less credit notes means nothing.
        Assert.False(b2c.GetProperty("net").TryGetProperty("count", out _));
        Assert.False(summary.GetProperty("total").TryGetProperty("count", out _));
    }

    [Fact]
    [Trait("Scenario", "BE-T-223")]
    public async Task TheSummary_NeedsAShortRange_InOrder_AndAnotherDayHoldsNothing()
    {
        var admin = await AsAsync(AshaId);

        await ExpectInvalidAsync(admin.GetAsync($"{TaxSummary}?fromDate=2026-01-01&toDate=2027-01-02"), "fromDate");
        await ExpectInvalidAsync(admin.GetAsync($"{TaxSummary}?fromDate=2026-11-10&toDate=2026-11-01"), "fromDate");
        await ExpectInvalidAsync(admin.GetAsync($"{TaxSummary}?fromDate=2026-11-10"), "toDate");
        var year = await GetAsync(admin, $"{TaxSummary}?fromDate=2026-01-01&toDate=2027-01-01");
        Assert.Equal(0m, Dec(year.GetProperty("total"), "total"));
        Assert.Equal(["b2b", "b2c"], year.GetProperty("rows").EnumerateArray().Select(r => Str(r, "invoiceType")!));
        await RefusedAsync((await StaffWithAsync("products:view")).GetAsync($"{TaxSummary}?fromDate=2026-11-01&toDate=2026-11-30"), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-224")]
    public async Task ASixDigitHsn_IsNotRequiredYet_ShortCodesPassOnInvoicesAndChallans()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "HS-1", Held("B1", 20));

        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        await ExpectAsync(SendChallanAsync(admin, "other", null, [Sent(goods.ProductId, 1)], "Someone"), HttpStatusCode.Created);
    }
}

/// <summary>The six-digit HSN check switched on by a test double of the requirement (the real one is off until the turnover rule applies).</summary>
[Trait("Batch", "WB-2.2.4")]
public sealed class HsnRequirementTests : ReturnsTestBase
{
    public HsnRequirementTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.ServiceOverrides.Add(services => services.AddSingleton<Kalgee.Application.Sales.IHsnRequirement>(new RequiredHsn()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-224")]
    public async Task WhenSwitchedOn_AShortCodeIsRefusedWithItsLine_AndASixDigitCodePasses()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "HS-2", Held("B1", 20));

        var refused = await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1))), 422, "hsn-six-digits-required");
        Assert.Equal(0, refused.GetProperty("lineIndex").GetInt32());
        await RefusedAsync(SendChallanAsync(admin, "other", null, [Sent(goods.ProductId, 1)], "Someone"), 422, "hsn-six-digits-required");
        Assert.Equal(20m, await OnHandAsync(admin, goods.StockItemId));
        await Factory.ExecuteAsOwnerAsync("update products set hsn_code = 210690");
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
    }

    private sealed class RequiredHsn : Kalgee.Application.Sales.IHsnRequirement
    {
        public Task<bool> RequiresSixDigitsAsync(Guid companyId, DateOnly onDate, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
