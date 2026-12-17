using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>Issue of GST sales invoices (WB-2.2.1, TS-030): batches, stock, tax, type, numbers and replay.</summary>
[Trait("Batch", "WB-2.2.1")]
public sealed class SalesInvoiceTests : SalesTestBase
{
    public SalesInvoiceTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-196")]
    public async Task Fefo_TakesTheEarliestBatchThatHasNotExpired_AndSplitsALine()
    {
        SetDay(2027, 1, 1);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(
            admin,
            "F-1",
            Held("LATE", 8, "2027-01-20", sellingPrice: 90),
            Held("EARLY", 10, "2027-01-10", sellingPrice: 80),
            Held("OLD", 4, "2026-12-31"),
            Held("TODAY", 1, "2027-01-01", sellingPrice: 70));

        // Expiring today is sold first; expired yesterday never.
        var today = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Equal("TODAY", Lines(today)[0].GetProperty("batchNumber").GetString());

        var preview = await PreviewedAsync(admin, Bill(Line(goods.ProductId, 5)));
        Assert.Equal("EARLY", preview.GetProperty("lines")[0].GetProperty("batchNumber").GetString());

        var first = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 5)));
        Assert.Equal("EARLY", Assert.Single(Lines(first)).GetProperty("batchNumber").GetString());
        Assert.Equal(17m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(2, await CountAsync("stock_movements where movement_source = 'sale'"));

        var split = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 13, discount: 10)));
        Assert.Equal(["EARLY", "LATE"], Lines(split).Select(l => l.GetProperty("batchNumber").GetString()!));
        Assert.Equal([5m, 8m], Lines(split).Select(l => Dec(l, "quantity")));
        Assert.Equal([80m, 90m], Lines(split).Select(l => Dec(l, "rate")));
        Assert.All(Lines(split), l => Assert.Equal(0, l.GetProperty("requestLineIndex").GetInt32()));
        Assert.Equal(10m, Lines(split).Sum(l => Dec(l, "discount")));

        var expired = await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1, goods.Batches["OLD"]))), 422, "batch-expired");
        Assert.Equal(0, expired.GetProperty("lineIndex").GetInt32());
        var problems = (await PreviewedAsync(admin, Bill(Line(goods.ProductId, 1, goods.Batches["OLD"])))).GetProperty("problems");
        Assert.Equal("batch-expired", problems[0].GetProperty("code").GetString());

        // The 4 expired units are on hand but cannot be sold.
        await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1))), 422, "insufficient-stock");
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-196")]
    public async Task APinnedBatch_IsTheOneSold()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "F-2", Held("A", 5, "2027-01-10"), Held("B", 5, "2027-01-20"));

        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 2, goods.Batches["B"])));

        Assert.Equal("B", Assert.Single(Lines(invoice)).GetProperty("batchNumber").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-T-196")]
    public async Task AChosenBatch_IsTakenBeforeFefoLinesCanUseIt()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "F-3", Held("A", 5, "2027-01-10"), Held("B", 5, "2027-01-20"));
        var body = Bill(Line(goods.ProductId, 5), Line(goods.ProductId, 5, goods.Batches["A"]));

        var preview = await PreviewedAsync(admin, body);
        Assert.Empty(preview.GetProperty("problems").EnumerateArray());
        Assert.Equal(["B", "A"], preview.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("batchNumber").GetString()!));

        var short1 = await RefusedAsync(
            CreateInvoice(admin, Bill(Line(goods.ProductId, 6), Line(goods.ProductId, 5, goods.Batches["A"]))), 422, "insufficient-stock");
        Assert.Equal((0, 5m), (short1.GetProperty("lineIndex").GetInt32(), Dec(short1, "available")));

        var invoice = await InvoicedAsync(admin, body);
        Assert.Equal(["B", "A"], Lines(invoice).Select(l => l.GetProperty("batchNumber").GetString()!));
        Assert.Equal([0, 1], Lines(invoice).Select(l => l.GetProperty("requestLineIndex").GetInt32()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-200")]
    public async Task AnImplausiblyOldDate_IsAFieldError()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "N-4");

        foreach (var date in new[] { "0001-01-01", "2017-06-30" })
        {
            var body = With(Bill(Line(goods.ProductId, 1)), "invoiceDate", date);
            await ExpectInvalidAsync(CreateInvoice(admin, body), "invoiceDate");
            await ExpectInvalidAsync(admin.PostAsJsonAsync(Preview, body), "invoiceDate");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-198")]
    public async Task Charges_KeepTheOrderTheyWereEnteredIn()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "T-3");
        string[] labels = ["Packing", "Freight", "Insurance"];

        var invoice = await InvoicedAsync(
            admin, With(Bill(Line(goods.ProductId, 1)), "charges", labels.Select(label => new { label, amount = 1, igstRate = 0 }).ToArray()));
        var read = await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}");

        Assert.Equal(labels, read.GetProperty("charges").EnumerateArray().Select(c => c.GetProperty("label").GetString()!));
        Assert.Equal(1, await CountAsync("sales_invoice_charges where line_no = 3 and label = 'Insurance'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-197")]
    public async Task AShortfall_RefusesTheWholeBill_AndUsesNoNumber()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "S-1", Held("B1", 2));
        var other = await GoodsAsync(admin, "S-2", Held("B1", 10));

        var refused = await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 3))), 422, "insufficient-stock");
        Assert.Equal((2m, 3m, 0), (Dec(refused, "available"), Dec(refused, "requested"), refused.GetProperty("lineIndex").GetInt32()));
        Assert.Contains("2 available, 3 requested", refused.GetProperty("detail").GetString(), StringComparison.Ordinal);

        var second = await RefusedAsync(
            CreateInvoice(admin, Bill(Line(other.ProductId, 1), Line(goods.ProductId, 3))), 422, "insufficient-stock");
        Assert.Equal(1, second.GetProperty("lineIndex").GetInt32());

        Assert.Equal(0, await CountAsync("sales_invoices"));
        Assert.Equal(0, await CountAsync("stock_movements where movement_source = 'sale'"));
        Assert.Equal(10m, await OnHandAsync(admin, other.StockItemId));
        var invoice = await InvoicedAsync(admin, Bill(Line(other.ProductId, 1)));
        Assert.Equal("INV/2627/00001", invoice.GetProperty("number").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-T-197")]
    public async Task TwoBillsForTheLastUnits_SellThemOnce_AndTheNumbersStayConsecutive()
    {
        const int Rounds = 25;
        var admin = await AsAsync(AshaId);
        var products = new List<Goods>();
        for (var i = 0; i < Rounds; i++)
        {
            products.Add(await GoodsAsync(admin, $"C-{i}", Held("B1", 3)));
        }

        var numbers = new List<string>();
        foreach (var goods in products)
        {
            using var barrier = new Barrier(2);
            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            {
                barrier.SignalAndWait();
                return CreateInvoice(admin, Bill(Line(goods.ProductId, 2)));
            })));
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], responses.Select(r => r.StatusCode).Order());
            foreach (var response in responses)
            {
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    numbers.Add((await ReadJsonAsync(response)).GetProperty("number").GetString()!);
                }

                response.Dispose();
            }

            Assert.Equal(1m, await OnHandAsync(admin, goods.StockItemId));
            await AssertLedgerAsync(goods.StockItemId);
        }

        Assert.Equal(Enumerable.Range(1, Rounds).Select(n => $"INV/2627/{n:00000}"), numbers);
    }

    [Fact]
    [Trait("Scenario", "BE-T-198")]
    public async Task PlaceOfSupply_DecidesTheTax_AndTheInvoiceKeepsItsRates()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "T-1");
        var outside = IdOf(await CustomerAsync(admin, "Outside Traders", gstin: Gstin("27")));
        var local = IdOf(await CustomerAsync(admin, "Local Traders"));
        var credit = With(Bill(Line(goods.ProductId, 2)), "billType", "credit");

        var inter = await InvoicedAsync(admin, With(credit, "customerId", outside));
        Assert.Equal(("inter-state", "27"), (inter.GetProperty("supplyType").GetString(), inter.GetProperty("placeOfSupplyStateCode").GetString()));
        Assert.Equal((200m, 0m, 0m, 24m, 224m), (Dec(inter, "taxableTotal"), Dec(inter, "cgstTotal"), Dec(inter, "sgstTotal"), Dec(inter, "igstTotal"), Dec(inter, "grandTotal")));

        var intra = await InvoicedAsync(admin, With(credit, "customerId", local));
        Assert.Equal(("intra-state", 12m, 12m, 0m), (intra.GetProperty("supplyType").GetString(), Dec(intra, "cgstTotal"), Dec(intra, "sgstTotal"), Dec(intra, "igstTotal")));

        var walkIn = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Equal(("intra-state", "24"), (walkIn.GetProperty("supplyType").GetString(), walkIn.GetProperty("placeOfSupplyStateCode").GetString()));

        var shipped = With(With(credit, "customerId", local), "shipTo", new { address = "1 Sample Road", stateCode = "29" });
        var preview = await PreviewedAsync(admin, shipped);
        Assert.Equal(("ship-to", "inter-state"), (preview.GetProperty("placeOfSupplySource").GetString(), preview.GetProperty("supplyType").GetString()));
        Assert.Contains(12m, preview.GetProperty("gstRates").EnumerateArray().Select(r => r.GetDecimal()));
        var toShip = await InvoicedAsync(admin, shipped);
        Assert.Equal(("29", "29", 24m), (toShip.GetProperty("placeOfSupplyStateCode").GetString(), toShip.GetProperty("shipTo").GetProperty("stateCode").GetString(), Dec(toShip, "igstTotal")));

        var chosen = With(With(credit, "customerId", local), "placeOfSupplyStateCode", "27");
        Assert.Equal("chosen", (await PreviewedAsync(admin, chosen)).GetProperty("placeOfSupplySource").GetString());
        Assert.Equal("inter-state", (await InvoicedAsync(admin, chosen)).GetProperty("supplyType").GetString());

        // The product's rate changes; the invoice keeps the 12 % it was issued with.
        await Factory.ExecuteAsOwnerAsync($"update products set cgst_rate = 9, sgst_rate = 9, igst_rate = 18 where id = '{goods.ProductId}'");
        var read = await GetAsync(admin, $"{Invoices}/{IdOf(intra)}");
        Assert.Equal((6m, 6m, 12m, 12m, 224m), (
            Dec(Lines(read)[0].GetProperty("tax"), "cgstRate"), Dec(Lines(read)[0].GetProperty("tax"), "sgstRate"),
            Dec(read, "cgstTotal"), Dec(read, "sgstTotal"), Dec(read, "grandTotal")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-198")]
    public async Task ChargesDiscountRoundingAndMrp()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "T-2", Held("B1", 20, sellingPrice: 33.33m, mrp: 112));

        var body = With(Bill(Line(goods.ProductId, 3, discount: 9.99m)), "charges", new[] { new { label = "Packing", amount = 10, igstRate = 18 } });
        var invoice = await InvoicedAsync(admin, body);

        // 3 x 33.33 - 9.99 = 90.00 at 12 %, packing 10 at 18 %.
        Assert.Equal((90m, 10m, 6.30m, 6.30m), (Dec(invoice, "taxableTotal"), Dec(invoice, "chargesTotal"), Dec(invoice, "cgstTotal"), Dec(invoice, "sgstTotal")));
        Assert.Equal((0.40m, 113m), (Dec(invoice, "roundOff"), Dec(invoice, "grandTotal")));
        Assert.Equal("Packing", invoice.GetProperty("charges")[0].GetProperty("label").GetString());
        Assert.Equal("Rupees One Hundred Thirteen Only", invoice.GetProperty("amountInWords").GetString());

        // 100 + 12 % is the MRP of 112; a paisa more is above it.
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1, rate: 100)));
        var above = await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1, rate: 100.01m))), 422, "price-above-mrp");
        Assert.Equal((112m, 0), (Dec(above, "mrp"), above.GetProperty("lineIndex").GetInt32()));
        var preview = await PreviewedAsync(admin, Bill(Line(goods.ProductId, 1, rate: 100.01m)));
        Assert.Equal("price-above-mrp", preview.GetProperty("problems")[0].GetProperty("code").GetString());

        await ExpectInvalidAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1, discount: 40))), "lines[0].discount");
        await RefusedAsync(
            CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "charges", new[] { new { label = "Freight", amount = 1, igstRate = 7 } })),
            422,
            "rate-not-in-tax-master");
        Assert.Equal(16m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-199")]
    public async Task InvoiceType_IsSuggestedFromTheGstin_AndKept()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "B-1");
        var registered = IdOf(await CustomerAsync(admin, "Registered Stores", gstin: Gstin("24")));
        var plain = IdOf(await CustomerAsync(admin, "Plain Stores"));
        var body = With(Bill(Line(goods.ProductId, 1)), "customerId", registered);

        var preview = await PreviewedAsync(admin, body);
        Assert.Equal("b2b", preview.GetProperty("suggestedInvoiceType").GetString());
        Assert.Equal("b2b", (await InvoicedAsync(admin, body)).GetProperty("invoiceType").GetString());

        var consumer = await InvoicedAsync(admin, With(body, "invoiceType", "b2c"));
        var read = await GetAsync(admin, $"{Invoices}/{IdOf(consumer)}");
        Assert.Equal(("b2c", Gstin("24")), (read.GetProperty("invoiceType").GetString(), read.GetProperty("buyer").GetProperty("gstin").GetString()));

        var typed = await InvoicedAsync(admin, With(With(Bill(Line(goods.ProductId, 1)), "customerId", plain), "buyerGstin", Gstin("27")));
        Assert.Equal(("b2b", "inter-state"), (typed.GetProperty("invoiceType").GetString(), typed.GetProperty("supplyType").GetString()));

        await RefusedAsync(CreateInvoice(admin, With(With(body, "customerId", plain), "invoiceType", "b2b")), 422, "b2b-needs-gstin");
        await RefusedAsync(CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "invoiceType", "b2b")), 422, "b2b-needs-gstin");
    }

    [Fact]
    [Trait("Scenario", "BE-T-200")]
    public async Task ParallelBills_GetUniqueConsecutiveNumbers()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "N-1");

        var created = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => InvoicedAsync(admin, Bill(Line(goods.ProductId, 1))))));

        Assert.Equal(
            Enumerable.Range(1, 20).Select(n => $"INV/2627/{n:00000}"),
            created.Select(i => i.GetProperty("number").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(30m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-200")]
    public async Task TheSeries_RestartsOnAprilFirst_ContinuesAfterAPrefixChange_AndKeepsDateOrder()
    {
        SetDay(2027, 3, 31);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "N-2");
        Assert.Equal("INV/2627/00001", (await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)))).GetProperty("number").GetString());

        SetDay(2027, 4, 1);
        admin = await AsAsync(AshaId);
        Assert.Equal("INV/2728/00001", (await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)))).GetProperty("number").GetString());
        // The series of the earlier year is still dated in order on its own.
        Assert.Equal("INV/2627/00002", (await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "invoiceDate", "2027-03-31"))).GetProperty("number").GetString());
        await RefusedAsync(CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "invoiceDate", "2027-03-30")), 422, "invoice-date-before-last");
        await ExpectInvalidAsync(CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "invoiceDate", "2027-04-02")), "invoiceDate");

        var settings = await GetAsync(admin, "/v1/company/settings");
        using (var tooLong = await admin.PatchAsJsonAsync("/v1/company/settings", new { invoicePrefix = "ABCDEF", version = VersionOf(settings) }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        }

        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/settings", new { invoicePrefix = "SHOP", version = VersionOf(settings) }), HttpStatusCode.OK);
        Assert.Equal("SHOP/2728/00002", (await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)))).GetProperty("number").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-T-200")]
    public async Task ASixDigitNumber_IsAllowedOnlyWhileItFitsSixteenCharacters()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "N-3");
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        await Factory.ExecuteAsOwnerAsync("update document_sequences set last_number = 99999 where scope like 'SI:%'");

        Assert.Equal("INV/2627/100000", (await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)))).GetProperty("number").GetString());

        await Factory.ExecuteAsOwnerAsync(
            $"""
            insert into company_settings (id, company_id, invoice_prefix, created_at, updated_at)
            values (gen_random_uuid(), '{CompanyA}', 'ABCDE', now(), now())
            on conflict (company_id) do update set invoice_prefix = 'ABCDE'
            """);
        await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1))), 422, "invoice-number-too-long");
        Assert.Equal(48m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-201")]
    public async Task ARepeatedCreate_GivesOneInvoice_AndAFailureLeavesNothing()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "I-1");
        var device = Factory.Clock.UtcNow.AddMinutes(-10);
        var body = With(Bill(Line(goods.ProductId, 2)), "deviceCreatedAt", device);
        var key = Guid.NewGuid();

        var first = await ExpectAsync(CreateInvoice(admin, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(CreateInvoice(admin, body, key), HttpStatusCode.Created);
        await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 3)), key), 422, "idempotency-key-reused");
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Invoices, body), "Idempotency-Key");

        Assert.Equal(IdOf(first), IdOf(replay));
        Assert.Equal(1, await CountAsync("sales_invoices"));
        Assert.Equal(48m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(device, first.GetProperty("deviceCreatedAt").GetDateTimeOffset());
        Assert.Equal(Factory.Clock.UtcNow, first.GetProperty("createdAt").GetDateTimeOffset());

        // The insert of the invoice fails after the stock has been posted.
        await Factory.ExecuteAsOwnerAsync(
            """
            create function test_fail() returns trigger language plpgsql as $$ begin raise exception 'test failure'; end $$;
            create trigger trg_test_fail before insert on sales_invoices for each row execute function test_fail();
            """);
        var failed = Guid.NewGuid();
        using (var response = await CreateInvoice(admin, body, failed))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        }

        Assert.Equal(48m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(0, await CountAsync($"idempotency_keys where key = '{failed}'"));
        await Factory.ExecuteAsOwnerAsync("drop trigger trg_test_fail on sales_invoices");
        var retried = await ExpectAsync(CreateInvoice(admin, body, failed), HttpStatusCode.Created);
        Assert.Equal("INV/2627/00002", retried.GetProperty("number").GetString());
    }
}
