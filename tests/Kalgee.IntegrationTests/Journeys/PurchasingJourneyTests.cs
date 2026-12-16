using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Alerts;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Purchasing;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Journeys;

/// <summary>
/// MS-2.1 integration (TS-029, WB-2.1.5): the whole purchase flow as one journey over HTTP with the fake clock: low-stock alert, draft order, approval,
/// two receipts, a bill at a higher rate, a direct bill, payments, a return, then the ledger, ageing and bill PDF, and the books reconciled.
/// Every name and number is made up.
/// </summary>
[Trait("Batch", "WB-2.1.5")]
public sealed class PurchasingJourneyTests : PayablesTestBase
{
    private const string Orders = "/v1/purchase-orders";
    private const string Receipts = "/v1/goods-receipts";

    public PurchasingJourneyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-194")]
    public async Task Journey_AnOrderIsApproved_Received_Billed_Paid_Returned_AndTheBooksReconcile()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin, "24", "Sample Mills", 30, TestCompanies.Gstin("24", "SAMPL0004D"));
        var flour = await RawMaterialAsync(admin, "RM-FLOUR");
        var sugar = await RawMaterialAsync(admin, "RM-SUGAR");

        var order = await OrderFromLowStockAlertAsync(admin, supplier, flour);
        order = await ApproveAboveTheValueAsync(admin, order);
        var (first, second) = await ReceiveInTwoPartsAsync(admin, order);
        var billOne = await BillTheFirstReceiptAsync(admin, supplier, first, second, flour);
        var billTwo = await BilledAsync(admin, Direct(supplier, "SM-2", null, new { stockItemId = sugar, quantity = 20, rate = 100, igstRate = 0 }));
        Assert.Equal((2000m, 20m), (Dec(billTwo, "grandTotal"), await OnHandAsync(admin, sugar)));

        await PayAndReturnAsync(admin, supplier, billOne, billTwo);
        await ReadTheBooksAsync(admin, supplier, billOne, flour, sugar);
        await CompanyBSeesNothingAsync(admin, supplier, order, first, billOne);
    }

    /// <summary>Flour falls below its minimum; the alert becomes one draft order at the last price and the reorder quantity.</summary>
    private async Task<JsonElement> OrderFromLowStockAlertAsync(HttpClient admin, Guid supplier, Guid flour)
    {
        await OpenAsync(admin, flour, new { quantity = 1, unitCost = 50m });
        await Factory.ExecuteAsOwnerAsync(
            $"update stock_items set min_stock_qty = 10, reorder_qty = 100 where id = '{flour}'");
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(StockAlertJob.JobName, CancellationToken.None));
        var alert = await ScalarAsync($"select id::text from alerts where stock_item_id = '{flour}' and kind = 'low-stock'");

        var draft = await ExpectAsync(PostAsync(admin, $"/v1/alerts/{alert}/purchase-order", new { supplierId = supplier }), HttpStatusCode.Created);

        var line = draft.GetProperty("lines")[0];
        Assert.Equal(("draft", flour, 100m, 50m, 5000m), (Str(draft, "status"), line.GetProperty("stockItemId").GetGuid(), Dec(line, "quantity"), Dec(line, "rate"), Dec(draft, "grandTotal")));
        return draft;
    }

    /// <summary>Staff submit above the approval value and wait; the Company Admin approves.</summary>
    private async Task<JsonElement> ApproveAboveTheValueAsync(HttpClient admin, JsonElement draft)
    {
        var settings = await GetAsync(admin, "/v1/company/settings");
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/settings", new { version = VersionOf(settings), poApprovalValue = 1000 }), HttpStatusCode.OK);
        var staff = await StaffWithAsync("purchase_orders:view", "purchase_orders:create", "purchase_orders:edit");

        var waiting = await ExpectAsync(SendWithKeyAsync(staff, $"{Orders}/{IdOf(draft)}/submit", new { version = VersionOf(draft) }, Guid.NewGuid()), HttpStatusCode.Accepted);
        Assert.Equal(("draft", "pending"), (Str(waiting, "status"), Str(waiting, "approval")));

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var approved = await ExpectAsync(PostAsync(admin, $"{Orders}/{IdOf(draft)}/approve", new { version = VersionOf(waiting) }), HttpStatusCode.OK);
        Assert.Equal(("approved", "none"), (Str(approved, "status"), Str(approved, "approval")));
        return approved;
    }

    /// <summary>60 of 100 (partly received), then the last 40 (closed); the lots are made at the order's rate.</summary>
    private async Task<(JsonElement First, JsonElement Second)> ReceiveInTwoPartsAsync(HttpClient admin, JsonElement order)
    {
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var first = await ReceivedAsync(admin, order, 60);
        var partly = await GetAsync(admin, $"{Orders}/{IdOf(order)}");
        Assert.Equal(("partly-received", 40m), (Str(partly, "status"), Dec(partly.GetProperty("lines")[0], "openQty")));
        Assert.Equal(61m, await OnHandAsync(admin, partly.GetProperty("lines")[0].GetProperty("stockItemId").GetGuid()));

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var second = await ReceivedAsync(admin, order, 40);
        Assert.Equal("closed", Str(await GetAsync(admin, $"{Orders}/{IdOf(order)}"), "status"));
        Assert.Equal(["GRN/2627/00001", "GRN/2627/00002"], [Str(first, "number")!, Str(second, "number")!]);
        return (first, second);
    }

    /// <summary>The bill of 60 at 55 (the order said 50): the lot cost and the price history move; the second receipt is still open for billing.</summary>
    private async Task<JsonElement> BillTheFirstReceiptAsync(HttpClient admin, Guid supplier, JsonElement first, JsonElement second, Guid flour)
    {
        var draft = await GetAsync(admin, $"{Receipts}/{IdOf(second)}/bill-draft");
        Assert.Equal((40m, 50m), (Dec(draft.GetProperty("lines")[0], "unbilledQty"), Dec(draft.GetProperty("lines")[0], "poRate")));

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var bill = await BilledAsync(admin, OnReceipt(supplier, "SM-1", first, 60, 55, igst: 5));

        // 60 x 55 = 3300, 5 percent GST = 165.
        Assert.Equal(("PB/2627/00001", 3300m, 3465m, 3465m), (Str(bill, "number"), Dec(bill, "subtotal"), Dec(bill, "grandTotal"), Dec(bill, "outstanding")));
        var lot = bill.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
        Assert.Equal("55.0000 60.000", await ScalarAsync($"select unit_cost::text || ' ' || qty_on_hand::text from inventory_lots where id = '{lot}'"));
        Assert.Equal(101m, await OnHandAsync(admin, flour));
        var material = Assert.Single(await ItemsAsync(admin, "/v1/raw-materials?q=RM-FLOUR"));
        var history = await GetAsync(admin, $"/v1/raw-materials/{IdOf(material)}/price-history");
        Assert.Equal(55m, Dec(history, "latestPrice"));
        return bill;
    }

    /// <summary>A part payment, an advance of which 2,000 settles the direct bill, and a return of 5 bags from the first bill.</summary>
    private async Task PayAndReturnAsync(HttpClient admin, Guid supplier, JsonElement billOne, JsonElement billTwo)
    {
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var part = await PaidAsync(admin, supplier, 1000, (IdOf(billOne), 1000));
        Assert.Equal((1000m, 0m), (Dec(part, "allocatedAmount"), Dec(part, "unallocatedAmount")));

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var advance = await PaidAsync(admin, supplier, 3000);
        Assert.Equal(3000m, Dec(advance, "unallocatedAmount"));
        var settled = await ExpectAsync(AllocateAsync(admin, advance, (IdOf(billTwo), 2000)), HttpStatusCode.OK);
        Assert.Equal((2000m, 1000m), (Dec(settled, "allocatedAmount"), Dec(settled, "unallocatedAmount")));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"{Bills}/{IdOf(billTwo)}"), "outstanding"));

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddSeconds(10);
        var note = await ExpectAsync(ReturnAsync(admin, billOne, 5), HttpStatusCode.Created);
        // 5 x 55 = 275, 5 percent GST = 13.75.
        Assert.Equal(("DN/2627/00001", 275m, 288.75m), (Str(note, "number"), Dec(note, "taxableTotal"), Dec(note, "grandTotal")));
    }

    /// <summary>On hand = the ledger, balance = bills - payments - debit notes, ageing = outstanding - unallocated; the ledger and the PDF show the same.</summary>
    private async Task ReadTheBooksAsync(HttpClient admin, Guid supplier, JsonElement billOne, Guid flour, Guid sugar)
    {
        // Stock: flour 1 + 60 + 40 - 5, sugar 20; each is the sum of its movements.
        Assert.Equal((96m, 20m), (await OnHandAsync(admin, flour), await OnHandAsync(admin, sugar)));
        foreach (var item in new[] { flour, sugar })
        {
            var onHand = await OnHandAsync(admin, item);
            Assert.Equal(onHand, decimal.Parse(await ScalarAsync($"select coalesce(sum(qty_delta), 0)::text from stock_movements where stock_item_id = '{item}'"), System.Globalization.CultureInfo.InvariantCulture));
            await AssertLedgerAsync(item);
        }

        // Supplier: bills 3465 + 2000, payments 1000 + 3000, debit note 288.75.
        var sums = await ScalarAsync(
            $"""
            select (select coalesce(sum(grand_total), 0) from purchase_bills where supplier_id = '{supplier}')::text || ' ' ||
                   (select coalesce(sum(amount), 0) from supplier_payments where supplier_id = '{supplier}')::text || ' ' ||
                   (select coalesce(sum(grand_total), 0) from debit_notes where supplier_id = '{supplier}')::text
            """);
        Assert.Equal("5465.00 4000.00 288.75", sums);
        var ledger = await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger");
        Assert.Equal((0m, 5465m - 4000m - 288.75m), (Dec(ledger, "openingBalance"), Dec(ledger, "closingBalance")));
        Assert.Equal(
            ["bill", "bill", "debit-note", "payment", "payment"],
            ledger.GetProperty("items").EnumerateArray().Select(i => Str(i, "documentType")!).Order(StringComparer.Ordinal));
        Assert.Equal(1176.25m, Dec(ledger.GetProperty("items").EnumerateArray().Last(), "balance"));

        // Bill one: 3465 - 1000 paid - 288.75 returned.
        var read = await GetAsync(admin, $"{Bills}/{IdOf(billOne)}");
        Assert.Equal((2176.25m, 1000m, 288.75m), (Dec(read, "outstanding"), Dec(read, "paidAmount"), Dec(read, "debitNoteTotal")));

        // Ageing 45 days on: bill one fell due after 30 days, so it is 15 days past due; 1,000 of the advance is unallocated.
        var ageing = await GetAsync(admin, $"/v1/payables/ageing?asOf={DaysAgo(-45)}");
        var totals = ageing.GetProperty("totals");
        Assert.Equal((0m, 2176.25m, 1000m, 1176.25m), (Dec(totals, "notDue"), Dec(totals, "days1To30"), Dec(totals, "unallocatedCredit"), Dec(totals, "net")));
        var outstanding = (await ItemsAsync(admin, Bills)).Sum(b => Dec(b, "outstanding"));
        Assert.Equal(outstanding - Dec(totals, "unallocatedCredit"), Dec(totals, "net"));

        using var response = await admin.GetAsync($"{Bills}/{IdOf(billOne)}/pdf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        var text = string.Join(' ', pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
        Assert.Contains("PB/2627/00001", text, StringComparison.Ordinal);
        Assert.Contains("3465.00", text, StringComparison.Ordinal);
    }

    /// <summary>Company B lists every purchasing route and sees nothing of A (AC 3); A's records answer 404 to B.</summary>
    private async Task CompanyBSeesNothingAsync(HttpClient admin, Guid supplier, JsonElement order, JsonElement receipt, JsonElement bill)
    {
        var other = await AsAsync(ChitraId);
        foreach (var route in new[] { Orders, Receipts, Bills, DebitNotes, Payments })
        {
            Assert.Empty(await ItemsAsync(other, route));
        }

        var ageing = await GetAsync(other, "/v1/payables/ageing");
        Assert.Equal((0L, 0m), (ageing.GetProperty("totalCount").GetInt64(), Dec(ageing.GetProperty("totals"), "net")));
        foreach (var route in new[] { $"{Orders}/{IdOf(order)}", $"{Receipts}/{IdOf(receipt)}", $"{Receipts}/{IdOf(receipt)}/bill-draft", $"{Bills}/{IdOf(bill)}", $"{Bills}/{IdOf(bill)}/pdf", $"/v1/suppliers/{supplier}/ledger" })
        {
            await ExpectProblemAsync(other.GetAsync(route), 404, "not-found");
        }

        // Company A still sees all of its own.
        Assert.Single(await ItemsAsync(admin, Orders));
        Assert.Equal(2, (await ItemsAsync(admin, Receipts)).Count);
        Assert.Equal(2, (await ItemsAsync(admin, Bills)).Count);
    }
}
