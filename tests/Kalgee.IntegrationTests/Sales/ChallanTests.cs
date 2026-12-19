using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>
/// Delivery challans: stock out without an invoice, partial invoicing, return of the unsold stock, the printed challan and the races on
/// the open quantity (TS-033 steps 2 and 3, SEC-BE-026, SEC-BE-027). Test data only.
/// </summary>
[Trait("Batch", "WB-2.2.4")]
public sealed class ChallanTests : ReturnsTestBase
{
    public ChallanTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-221")]
    public async Task AChallanOf10_TakesTheStockFromTheBatchesInExpiryOrder_WithoutAnInvoice()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-1", Held("LATER", 6, expiry: "2031-12-31"), Held("SOON", 6, expiry: "2029-12-31"));
        var customer = IdOf(await BusinessAsync(admin));

        var challan = await ChallanedAsync(admin, customer, Sent(goods.ProductId, 10));

        Assert.Equal(("DC/2627/00001", "on-approval", "open", customer), (Str(challan, "number"), Str(challan, "purpose"), Str(challan, "status"), challan.GetProperty("customerId").GetGuid()));
        Assert.Equal(1000m, Dec(challan, "valueTotal"));
        Assert.Equal([("SOON", 6m), ("LATER", 4m)], challan.GetProperty("lines").EnumerateArray().Select(l => (Str(l, "batchNumber")!, Dec(l, "quantity"))));
        Assert.All(challan.GetProperty("lines").EnumerateArray(), l => Assert.Equal((0m, 0m), (Dec(l, "invoicedQty"), Dec(l, "returnedQty"))));
        Assert.Equal(2m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(2, await CountAsync($"stock_movements where source_type = 'delivery-challan' and source_id = '{IdOf(challan)}' and movement_source = 'issue'"));
        Assert.Equal(0, await CountAsync("sales_invoices"));
        await AssertLedgerAsync(goods.StockItemId);
        Assert.Equal(IdOf(challan), IdOf(Assert.Single(await ItemsAsync(admin, $"{Challans}?status=open"))));
        Assert.Empty(await ItemsAsync(admin, $"{Challans}?status=closed"));
        Assert.Single(await ItemsAsync(admin, $"{Challans}?purpose=on-approval&q=DC/2627"));
        Assert.Equal(IdOf(challan), IdOf(await GetAsync(admin, $"{Challans}/{IdOf(challan)}")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-221")]
    public async Task AChallanOfMoreThanIsOnHand_IsRefused_AnExpiredBatchIsSkipped_AndAPinnedExpiredOneIsRefused()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-2", Held("OLD", 5, expiry: "2026-11-30"), Held("NEW", 5, expiry: "2030-12-31"));
        SetDay(2026, 12, 5);
        admin = await AsAsync(AshaId);

        var short1 = await RefusedAsync(SendChallanAsync(admin, "exhibition", null, [Sent(goods.ProductId, 10)], "Show stall"), 422, "insufficient-stock");
        Assert.Equal(0, short1.GetProperty("lineIndex").GetInt32());
        Assert.Equal(0, await CountAsync("delivery_challans"));
        Assert.Equal(10m, await OnHandAsync(admin, goods.StockItemId));

        var challan = await ExpectAsync(SendChallanAsync(admin, "exhibition", null, [Sent(goods.ProductId, 5)], "Show stall"), HttpStatusCode.Created);
        Assert.Equal(["NEW"], challan.GetProperty("lines").EnumerateArray().Select(l => Str(l, "batchNumber")!));
        await RefusedAsync(SendChallanAsync(admin, "exhibition", null, [Sent(goods.ProductId, 1, goods.Batches["OLD"])], "Show stall"), 422, "batch-expired");
    }

    [Fact]
    [Trait("Scenario", "BE-T-221")]
    public async Task AChallan_NeedsACustomerOrAConsignee_ARealPurpose_AndSellableProducts()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-3", Held("B1", 20));
        var lines = new[] { Sent(goods.ProductId, 1) };

        await ExpectInvalidAsync(SendChallanAsync(admin, "exhibition", null, lines), "consigneeName");
        await RefusedAsync(SendChallanAsync(admin, "gift", null, lines, "Someone"), 400, "malformed-request");
        await ExpectInvalidAsync(SendChallanAsync(admin, "other", null, [], "Someone"), "lines");
        await ExpectInvalidAsync(SendChallanAsync(admin, "other", null, [Sent(goods.ProductId, 0)], "Someone"), "lines[0].quantity");
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Challans, new { purpose = "other", consigneeName = "Someone", lines }), "Idempotency-Key");
        await RefusedAsync(SendChallanAsync(admin, "other", Guid.NewGuid(), lines), 404, "not-found");
        await RefusedAsync(SendChallanAsync(admin, "other", null, [Sent(Guid.NewGuid(), 1)], "Someone"), 404, "not-found");
        Assert.Equal(0, await CountAsync("delivery_challans"));

        var customer = await BusinessAsync(admin);
        await Factory.ExecuteAsOwnerAsync($"update customers set active = false where id = '{IdOf(customer)}'");
        await RefusedAsync(SendChallanAsync(admin, "other", IdOf(customer), lines), 422, "customer-inactive");
        var key = Guid.NewGuid();
        var first = await ExpectAsync(SendChallanAsync(admin, "other", null, lines, "Someone", key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendChallanAsync(admin, "other", null, lines, "Someone", key), HttpStatusCode.Created);
        Assert.Equal(IdOf(first), IdOf(replay));
        Assert.Equal(19m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-222")]
    public async Task AnInvoiceOfPartOfAChallan_TakesTheChallansBatches_WithoutMovingStock_AndTheRestIsReturned()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-4", Held("SOON", 20, expiry: "2029-12-31"));
        var customer = IdOf(await BusinessAsync(admin));
        var challan = await ChallanedAsync(admin, customer, Sent(goods.ProductId, 10));
        Assert.Equal(10m, await OnHandAsync(admin, goods.StockItemId));

        // 6 of the 10 are sold: from the batches of the challan, and the stock stays where it is.
        var invoice = await InvoicedAsync(admin, ChallanBill(challan, customer, (0, 6)));

        Assert.Equal((IdOf(challan), 600m, 672m), (invoice.GetProperty("deliveryChallanId").GetGuid(), Dec(invoice, "taxableTotal"), Dec(invoice, "grandTotal")));
        Assert.Equal(("SOON", 6m), (Str(Lines(invoice)[0], "batchNumber"), Dec(Lines(invoice)[0], "quantity")));
        Assert.Equal(10m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(0, await MovementsAsync("sales-invoice", IdOf(invoice)));
        var open = await GetAsync(admin, $"{Challans}/{IdOf(challan)}");
        Assert.Equal(("open", 6m), (Str(open, "status"), Dec(open.GetProperty("lines")[0], "invoicedQty")));
        Assert.Equal(Str(invoice, "number"), Str(Assert.Single(open.GetProperty("invoices").EnumerateArray()), "number"));

        // 5 more than are open (4) is refused with what is open.
        var refused = await RefusedAsync(CreateInvoice(admin, ChallanBill(challan, customer, (0, 5))), 422, "challan-quantity-exceeded");
        Assert.Equal((4m, 5m), (Dec(refused, "open"), Dec(refused, "requested")));
        await RefusedAsync(ReturnStockAsync(admin, challan, (0, 5)), 422, "challan-quantity-exceeded");

        // The rest comes back to the same batch and the challan is closed.
        var returned = await ExpectAsync(ReturnStockAsync(admin, challan, (0, 4)), HttpStatusCode.OK);
        Assert.Equal(("closed", 4m), (Str(returned, "status"), Dec(returned.GetProperty("lines")[0], "returnedQty")));
        Assert.Equal(14m, await BatchQuantityAsync(goods.Batches["SOON"]));
        Assert.Equal(14m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(1, await CountAsync($"stock_movements where source_type = 'delivery-challan-return' and source_id = '{IdOf(challan)}' and movement_source = 'return' and stock_batch_id = '{goods.Batches["SOON"]}'"));
        await AssertLedgerAsync(goods.StockItemId);
        await RefusedAsync(ReturnStockAsync(admin, challan, (0, 1)), 422, "challan-closed");
        await RefusedAsync(CreateInvoice(admin, ChallanBill(challan, customer, (0, 1))), 422, "challan-closed");
        await RefusedAsync(admin.PostAsJsonAsync(Preview, ChallanBill(challan, customer, (0, 1))), 422, "challan-closed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-222")]
    public async Task AChallanInvoice_NeedsTheChallansCustomer_AndItsLines_AndIsNotCancelled()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-5", Held("B1", 30));
        var customer = IdOf(await BusinessAsync(admin));
        var other = IdOf(await CustomerAsync(admin, "Other Stores"));
        var challan = await ChallanedAsync(admin, customer, Sent(goods.ProductId, 10));
        var walkIn = await ChallanedAsync(admin, null, Sent(goods.ProductId, 3));

        await ExpectInvalidAsync(CreateInvoice(admin, ChallanBill(challan, other, (0, 1))), "customerId");
        await ExpectInvalidAsync(CreateInvoice(admin, With(ChallanBill(challan, customer, (0, 1)), "lines", new[] { Line(goods.ProductId, 1) })), "lines");
        await ExpectInvalidAsync(CreateInvoice(admin, Bill(new { deliveryChallanLineId = Guid.NewGuid(), quantity = 1 })), "lines");
        await RefusedAsync(CreateInvoice(admin, With(ChallanBill(challan, customer, (0, 1)), "deliveryChallanId", Guid.NewGuid())), 404, "not-found");
        await RefusedAsync(CreateInvoice(admin, With(ChallanBill(challan, customer, (0, 1)), "lines", ChallanBill(walkIn, null, (0, 1))["lines"])), 404, "not-found");
        Assert.Equal(0, await CountAsync("sales_invoices"));

        var preview = await PreviewedAsync(admin, ChallanBill(challan, customer, (0, 2)));
        Assert.Equal(224m, Dec(preview, "grandTotal"));
        Assert.Equal(0, await CountAsync("sales_invoices"));

        // A cash sale to a walk-in is fine for a challan without a customer.
        var cash = await InvoicedAsync(admin, ChallanBill(walkIn, null, (0, 3)));
        Assert.Equal(("cash", "b2c"), (Str(cash, "billType"), Str(cash, "invoiceType")));
        Assert.Equal("closed", Str(await GetAsync(admin, $"{Challans}/{IdOf(walkIn)}"), "status"));

        // Goods that went out on a challan are taken back by a credit note, not by cancelling.
        var credit = await InvoicedAsync(admin, ChallanBill(challan, customer, (0, 2)));
        await RefusedAsync(SendWithKeyAsync(admin, $"{Invoices}/{IdOf(credit)}/cancel", new { reason = "Mistake", version = VersionOf(credit) }, Guid.NewGuid()), 422, "invoice-not-cancellable");
        var note = await ReturnedAsync(admin, credit, 1);
        Assert.Equal(("b2b", 112m), (Str(note, "invoiceType"), Dec(note, "grandTotal")));
        // The stock of a challan sale went out with the challan: a return of it puts it back in the same batch.
        Assert.Equal(18m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-222")]
    public async Task TheChallanPdf_SaysDeliveryChallan_NotATaxInvoice_OnA4AndOnARoll()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-6", Held("B1", 30));
        var challan = await ExpectAsync(SendChallanAsync(admin, "exhibition", null, [Sent(goods.ProductId, 3)], "Spring Fair Stall"), HttpStatusCode.Created);

        foreach (var format in new[] { "a4", "thermal" })
        {
            var text = await PdfTextAsync(admin, $"{Challans}/{IdOf(challan)}/pdf?format={format}");
            Assert.Contains("Delivery Challan", text, StringComparison.Ordinal);
            Assert.Contains("Not a tax invoice", text, StringComparison.Ordinal);
            Assert.Contains("DC/2627/00001", text, StringComparison.Ordinal);
            Assert.Contains("Spring Fair Stall", text, StringComparison.Ordinal);
            Assert.DoesNotContain("CGST", text, StringComparison.Ordinal);
        }

        await RefusedAsync(admin.GetAsync($"{Challans}/{Guid.NewGuid()}/pdf"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-222")]
    public async Task TwoInvoicesForTheLastUnitsOfAChallanLine_AtTheSameTime_LetExactlyOneThrough()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-7", Held("B1", 300));
        var customer = IdOf(await BusinessAsync(admin));
        for (var iteration = 0; iteration < 10; iteration++)
        {
            var challan = await ChallanedAsync(admin, customer, Sent(goods.ProductId, 10));
            await InvoicedAsync(admin, ChallanBill(challan, customer, (0, 6)));
            var responses = await TogetherAsync(_ => CreateInvoice(admin, ChallanBill(challan, customer, (0, 4))));
            try
            {
                Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], responses.Select(r => r.StatusCode).Order());
                await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.UnprocessableEntity), 422, "challan-closed");
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            var read = await GetAsync(admin, $"{Challans}/{IdOf(challan)}");
            Assert.Equal((10m, "closed"), (Dec(read.GetProperty("lines")[0], "invoicedQty") + Dec(read.GetProperty("lines")[0], "returnedQty"), Str(read, "status")));
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-222")]
    public async Task AReturnOfChallanStock_AndAnInvoiceOfIt_AtTheSameTime_LetExactlyOneThrough()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-8", Held("B1", 100));
        var customer = IdOf(await BusinessAsync(admin));
        for (var iteration = 0; iteration < 10; iteration++)
        {
            var challan = await ChallanedAsync(admin, customer, Sent(goods.ProductId, 5));
            var responses = await TogetherAsync(n => n == 0 ? CreateInvoice(admin, ChallanBill(challan, customer, (0, 5))) : ReturnStockAsync(admin, challan, (0, 5)));
            try
            {
                Assert.Equal(1, responses.Count(r => r.IsSuccessStatusCode));
                Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            Assert.Equal("closed", Str(await GetAsync(admin, $"{Challans}/{IdOf(challan)}"), "status"));
        }

        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-221")]
    public async Task Challans_NeedTheirOwnPermissions()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "DC-9", Held("B1", 10));
        var challan = await ChallanedAsync(admin, null, Sent(goods.ProductId, 2));
        var viewer = await StaffWithAsync("delivery_challans:view");

        Assert.Single(await ItemsAsync(viewer, Challans));
        await GetAsync(viewer, $"{Challans}/{IdOf(challan)}");
        await RefusedAsync(SendChallanAsync(viewer, "other", null, [Sent(goods.ProductId, 1)], "Someone"), 403, "forbidden");
        await RefusedAsync(ReturnStockAsync(viewer, challan, (0, 1)), 403, "forbidden");
        await RefusedAsync((await StaffWithAsync("sales_invoices:view")).GetAsync(Challans), 403, "forbidden");
        Assert.Equal(1, await CountAsync("delivery_challans"));
    }
}
