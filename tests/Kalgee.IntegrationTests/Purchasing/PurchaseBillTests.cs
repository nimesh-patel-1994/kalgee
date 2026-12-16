using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Files;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Purchase bills: input GST, stock, lot cost, price history, the attached file (TS-027). Test data only.</summary>
[Trait("Batch", "WB-2.1.3")]
public sealed class PurchaseBillTests : StockTestBase
{
    private const string Orders = "/v1/purchase-orders";
    private const string Receipts = "/v1/goods-receipts";
    private const string Bills = "/v1/purchase-bills";

    public PurchaseBillTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["CompanyRateLimit:Burst"] = "10000";
    }

    private string Today => Factory.Clock.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    [Trait("Scenario", "BE-T-180")]
    public async Task ADirectBill_MakesTheLotAtItsNetRate_AndAFinishedGoodNeedsAnExpiry()
    {
        var (admin, _, goods) = await ProductAsync();
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);

        var bill = await BilledAsync(admin, Direct(supplier, "S-1", new { stockItemId = material, quantity = 100, rate = 52, igstRate = 5 }));

        Assert.Equal(("PB/2627/00001", 5200m, 130m, 130m, 5460m, 5460m), (
            Str(bill, "number"), Dec(bill, "subtotal"), Dec(bill, "cgstTotal"), Dec(bill, "sgstTotal"), Dec(bill, "grandTotal"), Dec(bill, "outstanding")));
        var line = bill.GetProperty("lines")[0];
        Assert.Equal(52m, Dec(line, "netRate"));
        Assert.Equal(100m, await OnHandAsync(admin, material));
        Assert.Equal("52.0000 100.000 purchase-bill", await ScalarAsync(
            $"select unit_cost::text || ' ' || qty_on_hand::text || ' ' || source_type from inventory_lots where id = '{line.GetProperty("holdingId").GetGuid()}'"));
        Assert.Equal(supplier.ToString(), await ScalarAsync($"select supplier_id::text from inventory_lots where source_id = '{IdOf(bill)}'"));
        Assert.Equal("purchase 100.000", await ScalarAsync($"select movement_source || ' ' || qty_delta::text from stock_movements where source_id = '{IdOf(bill)}'"));
        Assert.Equal("purchase 52.0000 100.000", await ScalarAsync(
            $"select source || ' ' || unit_price::text || ' ' || quantity::text from price_history where stock_item_id = '{material}'"));
        await AssertLedgerAsync(material);

        // A batch: the discount is taken off its cost, and the price history has it without a lot.
        await ExpectInvalidAsync(Create(admin, Direct(supplier, "S-2", new { stockItemId = goods, quantity = 3, rate = 40, igstRate = 5 })), "lines[0].holding.expiryDate");
        var batch = await BilledAsync(admin, Direct(supplier, "S-2", new { stockItemId = goods, quantity = 3, rate = 40, discount = 20, igstRate = 5, holding = new { expiryDate = "2030-12-31" } }));
        Assert.Equal("batch 33.3333", await ScalarAsync(
            $"select case when inventory_lot_id is null then 'batch' else 'lot' end || ' ' || unit_price::text from price_history where stock_item_id = '{goods}'"));
        Assert.Equal("33.3333", await ScalarAsync($"select unit_cost::text from stock_batches where source_id = '{IdOf(batch)}'"));

        await ExpectInvalidAsync(Create(admin, Direct(supplier, "S-3", new { stockItemId = material, quantity = 1, rate = 10, discount = 10.01m, igstRate = 0 })), "lines[0].discount");
        await ExpectProblemAsync(Create(admin, Direct(supplier, "S-3", new { stockItemId = material, quantity = 1, rate = 10, igstRate = 7 })), 422, "rate-not-in-tax-master");
        await ExpectInvalidAsync(Create(admin, new { supplierId = supplier, supplierBillNumber = "S-3", billDate = "2099-01-01", lines = new[] { new { stockItemId = material, quantity = 1, rate = 10, igstRate = 0 } } }), "billDate");
        object Charged(object freight, object otherCharges) => new { supplierId = supplier, supplierBillNumber = "S-4", billDate = Today, freight, otherCharges, lines = new[] { new { stockItemId = material, quantity = 1, rate = 10, igstRate = 0 } } };
        await ExpectInvalidAsync(Create(admin, Charged(10, 0)), "freightIgstRate");
        await ExpectInvalidAsync(Create(admin, Charged(0, 10)), "otherChargesIgstRate");
        Assert.Equal("2", await ScalarAsync("select count(*)::text from purchase_bills"));
        Assert.Equal(100m, await OnHandAsync(admin, material));
    }

    [Fact]
    [Trait("Scenario", "BE-T-181")]
    public async Task ABillOnAReceipt_PostsNoStock_AndTheLotTakesTheBillRate()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (material, 140, 50m));
        var first = await ReceivedAsync(admin, order, 100);
        var lot = first.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
        await ExpectAsync(AdjustAsync(admin, material, "reduce", 30, lot), HttpStatusCode.Created);

        var bill = await BilledAsync(admin, OnReceipt(supplier, "S-1", first, 100, 55));

        Assert.Equal((Str(first, "number"), IdOf(first)), (Str(bill, "goodsReceiptNumber"), bill.GetProperty("goodsReceiptId").GetGuid()));
        Assert.Equal(lot, bill.GetProperty("lines")[0].GetProperty("holdingId").GetGuid());
        Assert.Equal(70m, await OnHandAsync(admin, material));
        Assert.Equal("100.000 100.000", await ScalarAsync(
            $"select (select billed_qty from goods_receipt_lines where goods_receipt_id = '{IdOf(first)}')::text || ' ' || (select billed_qty from purchase_order_lines where purchase_order_id = '{IdOf(order)}')::text"));
        Assert.Equal("55.0000", await ScalarAsync($"select unit_cost::text from inventory_lots where id = '{lot}'"));
        // What was already used keeps its cost.
        Assert.Equal("50,50", await ScalarAsync($"select string_agg(trim_scale(unit_cost)::text, ',' order by occurred_at, id) from stock_movements where stock_item_id = '{material}'"));
        var value = await ExpectAsync(admin.GetAsync("/v1/stock/valuation?itemType=raw-material"), HttpStatusCode.OK);
        Assert.Equal(70 * 55m, Dec(value, "totalAtCost"));
        Assert.Equal("purchase 55.0000 1", await ScalarAsync(
            $"select max(source) || ' ' || max(unit_price)::text || ' ' || count(*)::text from price_history where stock_item_id = '{material}'"));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from audit_log where entity_type = 'inventoryLot' and entity_id = '{lot}' and action = 'update' and changes::text like '%unitCost%'"));
        var read = await ExpectAsync(admin.GetAsync($"{Receipts}/{IdOf(first)}"), HttpStatusCode.OK);
        // The receipt shows the rate it was received at, not the lot's cost after the bill.
        Assert.Equal((true, 50m), (read.GetProperty("fullyBilled").GetBoolean(), Dec(read.GetProperty("lines")[0], "unitCost")));

        var second = await ReceivedAsync(admin, order, 40);
        var secondLot = second.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
        await BilledAsync(admin, OnReceipt(supplier, "S-2", second, 20, 60));
        Assert.Equal("55.0000", await ScalarAsync($"select unit_cost::text from inventory_lots where id = '{secondLot}'"));
        using (var over = await Create(admin, OnReceipt(supplier, "S-3", second, 21, 60)))
        {
            var problem = await over.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((422, "bill-exceeds-received", 20m), ((int)over.StatusCode, Str(problem, "code"), Dec(problem, "unbilled")));
        }

        // The rest at another rate: both bills count.
        await BilledAsync(admin, OnReceipt(supplier, "S-3", second, 20, 70));
        Assert.Equal("65.0000", await ScalarAsync($"select unit_cost::text from inventory_lots where id = '{secondLot}'"));
        await ExpectProblemAsync(Create(admin, OnReceipt(supplier, "S-4", first, 1, 55)), 422, "bill-exceeds-received");
        var other = await SupplierAsync(admin, name: "Other Mills");
        await ExpectProblemAsync(Create(admin, OnReceipt(other, "S-4", first, 1, 55)), 422, "grn-supplier-mismatch");
        Assert.Equal(110m, await OnHandAsync(admin, material));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-181")]
    public async Task AnInactiveSupplier_IsBilledOnlyForGoodsAlreadyReceived()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (material, 10, 1m));
        var receipt = await ReceivedAsync(admin, order, 10);
        var current = await ExpectAsync(admin.GetAsync($"/v1/suppliers/{supplier}"), HttpStatusCode.OK);
        await ExpectAsync(
            admin.PutAsJsonAsync($"/v1/suppliers/{supplier}", new { name = "Sample Mills", stateCode = "24", active = false, version = VersionOf(current) }),
            HttpStatusCode.OK);

        await ExpectProblemAsync(Create(admin, Direct(supplier, "S-1", new { stockItemId = material, quantity = 1, rate = 1, igstRate = 0 })), 422, "supplier-inactive");
        await BilledAsync(admin, OnReceipt(supplier, "S-1", receipt, 10, 1));

        Assert.Equal(10m, await OnHandAsync(admin, material));
    }

    [Fact]
    [Trait("Scenario", "BE-T-181")]
    public async Task TwoBillsOfTheSameUnbilledQuantity_GiveExactlyOne()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        for (var i = 1; i <= 10; i++)
        {
            var order = await ApprovedAsync(admin, supplier, (material, 10, 1m));
            var receipt = await ReceivedAsync(admin, order, 10);
            var responses = await TogetherAsync(n => Create(admin, OnReceipt(supplier, $"S-{i}-{n}", receipt, 10, 2)));

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], responses);
            Assert.Equal("10.000", await ScalarAsync($"select billed_qty::text from goods_receipt_lines where goods_receipt_id = '{IdOf(receipt)}'"));
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-182")]
    public async Task ASupplierOfAnotherState_GivesIgstPerLine()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin, "27");
        var material = await RawMaterialAsync(admin);

        var bill = await BilledAsync(admin, new
        {
            supplierId = supplier,
            supplierBillNumber = "S-1",
            billDate = Today,
            freight = 100,
            freightIgstRate = 18,
            roundOff = 0.4m,
            lines = new[] { new { stockItemId = material, quantity = 1, rate = 100, igstRate = 18 } },
        });

        Assert.Equal(("inter-state", "27", 36m, 0m, 0m, 236.4m), (
            Str(bill, "supplyType"), Str(bill, "supplierStateCode"), Dec(bill, "igstTotal"), Dec(bill, "cgstTotal"), Dec(bill, "sgstTotal"), Dec(bill, "grandTotal")));
        var tax = bill.GetProperty("lines")[0].GetProperty("tax");
        Assert.Equal((18m, 18m, 0m, 0m, 0m), (Dec(tax, "igstRate"), Dec(tax, "igstAmount"), Dec(tax, "cgstAmount"), Dec(tax, "sgstAmount"), Dec(tax, "cgstRate")));
        Assert.Equal(18m, Dec(bill.GetProperty("freightTax"), "igstAmount"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-183")]
    public async Task ASavedBill_KeepsItsRates_WhenTheProductChanges()
    {
        var (admin, product, goods) = await ProductAsync();
        var supplier = await SupplierAsync(admin);
        var bill = await BilledAsync(admin, Direct(supplier, "S-1", new { stockItemId = goods, quantity = 10, rate = 10, igstRate = 12, holding = new { expiryDate = "2030-12-31" } }));

        var body = Body(product.GetProperty("unitId").GetGuid(), product.GetProperty("categoryId").GetGuid(), "SKU-1", "Item SKU-1");
        body["taxOnDefault"] = false;
        body["rates"] = new { cgstRate = 9m, sgstRate = 9m, igstRate = 18m };
        body["hsnCode"] = "0904";
        await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(product)}", WithVersion(body, product)), HttpStatusCode.OK);

        var read = await ExpectAsync(admin.GetAsync($"{Bills}/{IdOf(bill)}"), HttpStatusCode.OK);
        var tax = read.GetProperty("lines")[0].GetProperty("tax");
        Assert.Equal((6m, 6m, 6m, 6m, 112m), (Dec(tax, "cgstRate"), Dec(tax, "sgstRate"), Dec(tax, "cgstAmount"), Dec(tax, "sgstAmount"), Dec(read, "grandTotal")));
        Assert.Equal("2106", Str(read.GetProperty("lines")[0], "hsnCode"));
        Assert.Equal("2106", await ScalarAsync($"select hsn_code from purchase_bill_lines where purchase_bill_id = '{IdOf(bill)}'"));

        // The printed bill shows the same stored 12 percent (6 + 6) and amounts, not the product's new 18 (WB-2.1.3 leftover, AC 4).
        using var pdfResponse = await admin.GetAsync($"{Bills}/{IdOf(bill)}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResponse.StatusCode);
        using var pdf = PdfDocument.Open(await pdfResponse.Content.ReadAsByteArrayAsync());
        var text = string.Join(' ', pdf.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text));
        Assert.Contains("6% 6.00 + 6% 6.00", text, StringComparison.Ordinal);
        Assert.Contains("112.00", text, StringComparison.Ordinal);
        Assert.Contains("2106", text, StringComparison.Ordinal);
        Assert.DoesNotContain("9%", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-184")]
    public async Task ASuppliersBillNumber_IsEnteredOnce_AlsoTwoAtOnce_AndAKeyMakesOneBill()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var other = await SupplierAsync(admin, name: "Other Mills");
        var material = await RawMaterialAsync(admin);
        object Bill(Guid of, string number) => Direct(of, number, new { stockItemId = material, quantity = 1, rate = 1, igstRate = 0 });

        await BilledAsync(admin, Bill(supplier, "ab-1"));
        await ExpectProblemAsync(Create(admin, Bill(supplier, " AB-1 ")), 409, "bill-number-taken");
        await BilledAsync(admin, Bill(other, "AB-1"));

        for (var i = 1; i <= 10; i++)
        {
            var number = $"P-{i}";
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], await TogetherAsync(_ => Create(admin, Bill(supplier, number))));
        }

        var key = Guid.NewGuid();
        var body = Bill(supplier, "K-1");
        var first = await ExpectAsync(SendWithKeyAsync(admin, Bills, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, Bills, body, key), HttpStatusCode.Created);
        Assert.Equal((IdOf(first), Str(first, "number")), (IdOf(replay), Str(replay, "number")));
        await ExpectProblemAsync(SendWithKeyAsync(admin, Bills, Bill(supplier, "K-2"), key), 422, "idempotency-key-reused");
        using var noKey = await admin.PostAsJsonAsync(Bills, Bill(supplier, "K-3"));
        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);

        Assert.Equal("13 13 13.000", await ScalarAsync(
            $"select (select count(*) from purchase_bills)::text || ' ' || (select count(*) from stock_movements)::text || ' ' || (select on_hand_qty from stock_items where id = '{material}')::text"));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-185")]
    public async Task ThePrefill_TheFile_TheFilters_AndTheTenant()
    {
        var (admin, _, goods) = await ProductAsync();
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (material, 100, 12.5m), (goods, 10, 40m));
        var receipt = await ExpectAsync(
            SendWithKeyAsync(
                admin,
                Receipts,
                new
                {
                    purchaseOrderId = IdOf(order),
                    lines = new object[]
                    {
                        new { purchaseOrderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 100 },
                        new { purchaseOrderLineId = order.GetProperty("lines")[1].GetProperty("id").GetGuid(), quantity = 10, holding = new { expiryDate = "2030-12-31" } },
                    },
                },
                Guid.NewGuid()),
            HttpStatusCode.Created);
        var draftPath = $"{Receipts}/{IdOf(receipt)}/bill-draft";
        await BilledAsync(admin, OnReceipt(supplier, "S-1", receipt, 100, 12.5m));

        // Half billed: only the unbilled line, at the order's rate and with the product's GST rate (the default, 12).
        var draft = await ExpectAsync(admin.GetAsync(draftPath), HttpStatusCode.OK);
        var line = Assert.Single(draft.GetProperty("lines").EnumerateArray());
        Assert.Equal((10m, 40m, 12m, "intra-state"), (Dec(line, "unbilledQty"), Dec(line, "poRate"), Dec(line, "igstRate"), Str(draft, "supplyType")));

        var pdf = await FileAsync(admin, Pdf(4 * 1024 * 1024), "bill.pdf");
        using (var refused = await admin.PostAsync(Files, Upload([(byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0], "bill.pdf", "purchase-bill")))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, refused.StatusCode);
        }

        using (var big = await admin.PostAsync(Files, Upload(Png(3 * 1024 * 1024), "big.png", "purchase-bill")))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, big.StatusCode);
        }

        var paid = await BilledAsync(admin, Direct(supplier, "FREE-1", new { stockItemId = material, quantity = 1, rate = 0, igstRate = 0 }));
        Assert.Equal(VersionOf(paid), VersionOf(await ExpectAsync(admin.GetAsync($"{Bills}/{IdOf(paid)}"), HttpStatusCode.OK)));
        var open = (await ItemsAsync(admin, $"{Bills}?status=open&supplierId={supplier}")).Single();
        var openPath = $"{Bills}/{IdOf(open)}";
        // With the version the create returned; after that change the same version is stale.
        var version = VersionOf(await ExpectAsync(admin.GetAsync(openPath), HttpStatusCode.OK));
        var attached = await ExpectAsync(admin.PutAsJsonAsync($"{openPath}/attachment", new { fileId = pdf, version }), HttpStatusCode.OK);
        Assert.NotEqual(version, VersionOf(attached));
        var second = await FileAsync(admin, Pdf(200), "second.pdf");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{openPath}/attachment", new { fileId = second, version }), 409, "conflict-version");
        Assert.Equal(pdf, (await ExpectAsync(admin.GetAsync(openPath), HttpStatusCode.OK)).GetProperty("attachment").GetProperty("id").GetGuid());
        Assert.Equal(("application/pdf", pdf), (Str(attached.GetProperty("attachment"), "contentType"), attached.GetProperty("attachment").GetProperty("id").GetGuid()));
        using (var download = await admin.GetAsync($"{Files}/{pdf}"))
        {
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        }

        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Bills}/{IdOf(paid)}/attachment", new { fileId = pdf, version = 0 }), 409, "image-in-use");
        await ExpectProblemAsync(
            Create(admin, new { supplierId = supplier, supplierBillNumber = "S-9", billDate = Today, attachmentFileId = pdf, lines = new[] { new { stockItemId = material, quantity = 1, rate = 1, igstRate = 0 } } }),
            409,
            "image-in-use");

        Assert.Equal(["FREE-1"], (await ItemsAsync(admin, $"{Bills}?status=paid")).Select(b => Str(b, "supplierBillNumber")));
        Assert.Equal(2, (await ItemsAsync(admin, $"{Bills}?fromDate={Today}&toDate={Today}")).Count);
        Assert.Empty(await ItemsAsync(admin, $"{Bills}?toDate=2020-01-01"));
        Assert.Single(await ItemsAsync(admin, $"{Bills}?q=free"));
        Assert.Single(await ItemsAsync(admin, $"{Bills}?q=pb/2627/00002"));
        using (var bad = await admin.GetAsync($"{Bills}?status=late"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        var viewer = await StaffWithAsync("purchase_bills:view");
        await ExpectAsync(viewer.GetAsync(openPath), HttpStatusCode.OK);
        foreach (var refused in new[]
        {
            await viewer.GetAsync(draftPath),
            await Create(viewer, OnReceipt(supplier, "S-10", receipt, 1, 1)),
            await viewer.PutAsJsonAsync($"{openPath}/attachment", new { fileId = pdf, version = 0 }),
            await viewer.PostAsync(Files, Upload(Pdf(100), "bill.pdf", "purchase-bill")),
        })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }

        var stranger = await AsAsync(ChitraId);
        var foreign = await FileAsync(stranger, Pdf(100), "bill.pdf");
        await ExpectProblemAsync(stranger.GetAsync(openPath), 404, "not-found");
        await ExpectProblemAsync(stranger.GetAsync(draftPath), 404, "not-found");
        await ExpectProblemAsync(stranger.PutAsJsonAsync($"{openPath}/attachment", new { fileId = foreign, version = 0 }), 404, "not-found");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{openPath}/attachment", new { fileId = foreign, version = 0 }), 404, "not-found");
        await ExpectProblemAsync(Create(stranger, OnReceipt(supplier, "S-11", receipt, 1, 1)), 404, "not-found");
        Assert.Empty(await ItemsAsync(stranger, Bills));

        // The clean-up keeps the file a bill holds.
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddHours(25);
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(OrphanFileCleanupJob.JobName, CancellationToken.None));
        Assert.Equal("1 0", await ScalarAsync(
            $"select (select count(*) from files where id = '{pdf}')::text || ' ' || (select count(*) from files where id = '{foreign}')::text"));
    }

    private static decimal Dec(JsonElement element, string property) => element.GetProperty(property).GetDecimal();

    private static byte[] Pdf(int size)
    {
        var content = new byte[size];
        "%PDF-1.7"u8.CopyTo(content);
        return content;
    }

    private static async Task<Guid> FileAsync(HttpClient client, byte[] content, string name)
    {
        using var form = Upload(content, name, "purchase-bill");
        return IdOf(await ExpectAsync(client.PostAsync(Files, form), HttpStatusCode.Created));
    }

    private static async Task<Guid> SupplierAsync(HttpClient admin, string state = "24", string name = "Sample Mills") =>
        IdOf(await CreateAsync(admin, "/v1/suppliers", new { name, stateCode = state }));

    private static async Task<JsonElement> ApprovedAsync(HttpClient admin, Guid supplier, params (Guid Item, decimal Quantity, decimal Rate)[] lines)
    {
        var draft = await ExpectAsync(
            PostAsync(admin, Orders, new { supplierId = supplier, lines = lines.Select(l => new { stockItemId = l.Item, quantity = l.Quantity, rate = l.Rate, igstRate = 0 }) }),
            HttpStatusCode.Created);
        return await ExpectAsync(SendWithKeyAsync(admin, $"{Orders}/{IdOf(draft)}/submit", new { version = VersionOf(draft) }, Guid.NewGuid()), HttpStatusCode.OK);
    }

    /// <summary>A receipt of the order's first line.</summary>
    private static Task<JsonElement> ReceivedAsync(HttpClient admin, JsonElement order, decimal quantity) =>
        ExpectAsync(
            SendWithKeyAsync(
                admin,
                Receipts,
                new { purchaseOrderId = IdOf(order), lines = new[] { new { purchaseOrderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity } } },
                Guid.NewGuid()),
            HttpStatusCode.Created);

    private object Direct(Guid supplierId, string supplierBillNumber, params object[] lines) =>
        new { supplierId, supplierBillNumber, billDate = Today, lines };

    /// <summary>A bill of the receipt's first line.</summary>
    private object OnReceipt(Guid supplierId, string supplierBillNumber, JsonElement receipt, decimal quantity, decimal rate) => new
    {
        supplierId,
        supplierBillNumber,
        billDate = Today,
        goodsReceiptId = IdOf(receipt),
        lines = new[] { new { goodsReceiptLineId = receipt.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity, rate, igstRate = 0 } },
    };

    private static Task<HttpResponseMessage> Create(HttpClient client, object body) => SendWithKeyAsync(client, Bills, body, Guid.NewGuid());

    private static Task<JsonElement> BilledAsync(HttpClient client, object body) => ExpectAsync(Create(client, body), HttpStatusCode.Created);

    /// <summary>Two requests released together; their status codes in order.</summary>
    private static async Task<HttpStatusCode[]> TogetherAsync(Func<int, Task<HttpResponseMessage>> send)
    {
        using var barrier = new Barrier(2);
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(n => Task.Run(() =>
        {
            barrier.SignalAndWait();
            return send(n);
        })));
        var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        return statuses;
    }
}
