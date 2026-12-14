using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Files;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Goods receipts into lots and batches, and their delivery photos (TS-026). Test data only.</summary>
[Trait("Batch", "WB-2.1.2")]
public sealed class GoodsReceiptTests : StockTestBase
{
    private const string Orders = "/v1/purchase-orders";
    private const string Receipts = "/v1/goods-receipts";

    public GoodsReceiptTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["CompanyRateLimit:Burst"] = "10000";
    }

    [Fact]
    [Trait("Scenario", "BE-T-174")]
    public async Task PartialAndFullReceipts_MoveTheOrder_AndNeverExceedTheOpenQuantity()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (item, 100, 12.5m));
        var line = LineId(order, 0);

        var first = await ReceivedAsync(admin, order, Line(line, 60));
        Assert.Equal("GRN/2627/00001", Str(first, "number"));
        var partly = await ExpectAsync(admin.GetAsync($"{Orders}/{IdOf(order)}"), HttpStatusCode.OK);
        var poLine = partly.GetProperty("lines")[0];
        Assert.Equal(("partly-received", 60m, 40m), (Str(partly, "status"), poLine.GetProperty("receivedQty").GetDecimal(), poLine.GetProperty("openQty").GetDecimal()));

        // Two lines of one receipt on one PO line are summed.
        var summed = await ProblemAsync(Receive(admin, order, Line(line, 30), Line(line, 11)), 422, "receipt-exceeds-open-quantity");
        Assert.Equal((line, 40m, 41m), (summed.GetProperty("purchaseOrderLineId").GetGuid(), summed.GetProperty("open").GetDecimal(), summed.GetProperty("requested").GetDecimal()));

        await ReceivedAsync(admin, order, Line(line, 40));
        Assert.Equal("closed", Str(await ExpectAsync(admin.GetAsync($"{Orders}/{IdOf(order)}"), HttpStatusCode.OK), "status"));
        await ExpectProblemAsync(Receive(admin, order, Line(line, 1)), 422, "po-not-receivable");

        var draft = await ExpectAsync(PostAsync(admin, Orders, new { supplierId = supplier, lines = new[] { new { stockItemId = item, quantity = 100, rate = 1, igstRate = 0 } } }), HttpStatusCode.Created);
        await ExpectProblemAsync(Receive(admin, draft, Line(LineId(draft, 0), 1)), 422, "po-not-receivable");
        var fresh = await ApprovedAsync(admin, supplier, (item, 100, 1m));
        var over = await ProblemAsync(Receive(admin, fresh, Line(LineId(fresh, 0), 101)), 422, "receipt-exceeds-open-quantity");
        Assert.Equal(100m, over.GetProperty("open").GetDecimal());
        // A line of another order, and a date in the future.
        await ExpectProblemAsync(Receive(admin, fresh, Line(line, 1)), 400, "validation-failed");
        await ExpectInvalidAsync(PostKeyedAsync(admin, new { purchaseOrderId = IdOf(fresh), receivedOn = "2099-01-01", lines = new[] { Line(LineId(fresh, 0), 1) } }), "receivedOn");

        var list = await ItemsAsync(admin, $"{Receipts}?purchaseOrderId={IdOf(order)}&supplierId={supplier}");
        Assert.Equal(["GRN/2627/00002", "GRN/2627/00001"], list.Select(r => Str(r, "number")));
        Assert.All(list, r => Assert.False(r.GetProperty("fullyBilled").GetBoolean()));
        Assert.Equal("100.000", await ScalarAsync($"select sum(quantity)::text from goods_receipt_lines where purchase_order_line_id = '{line}'"));
        await AssertLedgerAsync(item);
    }

    [Fact]
    [Trait("Scenario", "BE-T-175")]
    public async Task EachLine_MakesABatchOrALot_AtThePoRate()
    {
        var (admin, _, goods) = await ProductAsync();
        var (supplier, material) = await SupplierAndMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (goods, 10, 40m), (material, 5, 12.5m));
        var goodsLine = LineId(order, 0);
        var materialLine = LineId(order, 1);

        await ExpectInvalidAsync(Receive(admin, order, Line(goodsLine, 2), Line(materialLine, 1)), "lines[0].holding.expiryDate");
        var receipt = await ReceivedAsync(
            admin,
            order,
            new { purchaseOrderLineId = goodsLine, quantity = 4, holding = new { number = "B-1", manufacturedOn = "2026-10-01", expiryDate = "2030-12-31", mrp = 120 } },
            new { purchaseOrderLineId = materialLine, quantity = 2.5m });

        var lines = receipt.GetProperty("lines");
        Assert.Equal(("batch", "B-1", 40m, "2030-12-31"), (Str(lines[0], "holdingKind"), Str(lines[0], "holdingNumber"), lines[0].GetProperty("unitCost").GetDecimal(), Str(lines[0], "expiryDate")));
        Assert.Equal(("lot", 12.5m, 2.5m), (Str(lines[1], "holdingKind"), lines[1].GetProperty("unitCost").GetDecimal(), lines[1].GetProperty("quantity").GetDecimal()));
        Assert.Equal("120.00 95.00 goods-receipt", await ScalarAsync($"select mrp::text || ' ' || selling_price::text || ' ' || source_type from stock_batches where source_id = '{IdOf(receipt)}'"));
        Assert.Equal(supplier.ToString(), await ScalarAsync($"select supplier_id::text from inventory_lots where source_id = '{IdOf(receipt)}'"));
        // A batch has no supplier column: its supplier is the one of the receipt that made it. Cost and dates are its own.
        Assert.Equal(
            $"40 2026-10-01 2030-12-31 {supplier}",
            await ScalarAsync(
                $"select trim_scale(b.unit_cost)::text || ' ' || b.manufactured_on::text || ' ' || b.expiry_date::text || ' ' || g.supplier_id::text from stock_batches b join goods_receipts g on g.id = b.source_id where g.id = '{IdOf(receipt)}'"));
        Assert.Equal("12.5", await ScalarAsync($"select trim_scale(unit_cost)::text from inventory_lots where source_id = '{IdOf(receipt)}'"));
        Assert.Equal("2", await ScalarAsync($"select count(*)::text from stock_movements where source_id = '{IdOf(receipt)}' and movement_source = 'purchase' and source_type = 'goods-receipt'"));
        Assert.Equal((4m, 2.5m), (await OnHandAsync(admin, goods), await OnHandAsync(admin, material)));
        Assert.Equal(IdOf(receipt), IdOf(await ExpectAsync(admin.GetAsync($"{Receipts}/{IdOf(receipt)}"), HttpStatusCode.OK)));

        // A number the item has: nothing of the receipt is saved, the other line neither.
        await ExpectProblemAsync(
            Receive(admin, order, Line(materialLine, 1), new { purchaseOrderLineId = goodsLine, quantity = 1, holding = new { number = "B-1", expiryDate = "2030-12-31" } }),
            409,
            "holding-number-taken");
        Assert.Equal("1", await ScalarAsync("select count(*)::text from goods_receipts"));
        Assert.Equal((4m, 2.5m), (await OnHandAsync(admin, goods), await OnHandAsync(admin, material)));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-176")]
    public async Task AReplayedReceiptIsMadeOnce_AndAFaultSavesNothing()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (item, 10, 1m));
        var body = new { purchaseOrderId = IdOf(order), lines = new[] { Line(LineId(order, 0), 4) } };
        var key = Guid.NewGuid();

        await Factory.ExecuteAsOwnerAsync(
            """
            create function test_refuse_line() returns trigger language plpgsql as $$ begin raise exception 'test fault'; end $$;
            create trigger trg_test_refuse_line before insert on goods_receipt_lines for each row execute function test_refuse_line();
            """);
        using (var failed = await SendWithKeyAsync(admin, Receipts, body, key))
        {
            Assert.False(failed.IsSuccessStatusCode);
        }

        Assert.Equal("0 0 0", await ScalarAsync(
            "select (select count(*) from goods_receipts)::text || ' ' || (select count(*) from stock_movements)::text || ' ' || (select sum(received_qty)::int from purchase_order_lines)::text"));
        await Factory.ExecuteAsOwnerAsync("drop trigger trg_test_refuse_line on goods_receipt_lines; drop function test_refuse_line();");

        // No key was completed by the fault, so the same key now runs, once.
        var first = await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        Assert.Equal((IdOf(first), "GRN/2627/00001"), (IdOf(replay), Str(replay, "number")));
        Assert.Equal("1 1", await ScalarAsync("select (select count(*) from goods_receipts)::text || ' ' || (select count(*) from stock_movements)::text"));
        await ExpectProblemAsync(
            SendWithKeyAsync(admin, Receipts, new { purchaseOrderId = IdOf(order), lines = new[] { Line(LineId(order, 0), 5) } }, key), 422, "idempotency-key-reused");
        using var noKey = await admin.PostAsJsonAsync(Receipts, body);
        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
    }

    /// <summary>AC WB-2.1.2 #4 when both arrive together: the second waits, is told to, or gets the first answer.</summary>
    [Fact]
    [Trait("Scenario", "BE-T-176")]
    public async Task TheSameReceiptSentTwiceAtOnce_IsMadeOnce()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        for (var i = 1; i <= 10; i++)
        {
            var order = await ApprovedAsync(admin, supplier, (item, 10, 1m));
            var body = new { purchaseOrderId = IdOf(order), lines = new[] { Line(LineId(order, 0), 4) } };
            var key = Guid.NewGuid();
            using var barrier = new Barrier(2);
            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            {
                barrier.SignalAndWait();
                return SendWithKeyAsync(admin, Receipts, body, key);
            })));

            Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
            Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
            foreach (var response in responses)
            {
                response.Dispose();
            }

            Assert.Equal("1", await ScalarAsync($"select count(*)::text from goods_receipts where purchase_order_id = '{IdOf(order)}'"));
            Assert.Equal(i * 4m, await OnHandAsync(admin, item));
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-177")]
    public async Task TwoReceiptsOfTheSameOpenQuantity_GiveExactlyOne()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        for (var i = 1; i <= 25; i++)
        {
            var order = await ApprovedAsync(admin, supplier, (item, 10, 1m));
            using var barrier = new Barrier(2);
            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            {
                barrier.SignalAndWait();
                return Receive(admin, order, Line(LineId(order, 0), 10));
            })));

            Assert.Equal(
                [HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity],
                responses.Select(r => r.StatusCode).Order());
            foreach (var response in responses)
            {
                response.Dispose();
            }

            Assert.Equal("10.000 10.000 1", await ScalarAsync(
                $"""
                select (select received_qty from purchase_order_lines where purchase_order_id = '{IdOf(order)}')::text || ' ' ||
                       (select sum(l.qty_on_hand) from inventory_lots l join goods_receipts g on g.id = l.source_id where g.purchase_order_id = '{IdOf(order)}')::text || ' ' ||
                       (select count(*) from goods_receipts where purchase_order_id = '{IdOf(order)}')::text
                """));
            Assert.Equal(i * 10m, await OnHandAsync(admin, item));
        }

        await AssertLedgerAsync(item);
    }

    [Fact]
    [Trait("Scenario", "BE-T-178")]
    public async Task DeliveryPhotos_AreReencoded_Limited_AndStayInTheCompany()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (item, 100, 1m));
        var line = LineId(order, 0);

        // 1.5 MB with bytes after the image: stored as written again from the pixels, with renditions.
        var marker = "private-trailer"u8.ToArray();
        var photo = await PhotoAsync(admin, [.. TestImages.Noise(1250, 1250), .. marker]);
        using (var original = await admin.GetAsync($"{Files}/{photo}"))
        {
            var stored = await original.Content.ReadAsByteArrayAsync();
            Assert.Equal("image/png", FileService.DetectImageType(stored));
            Assert.Equal(-1, stored.AsSpan().IndexOf(marker));
        }

        Assert.Equal("true", await ScalarAsync($"select has_renditions::text from files where id = '{photo}'"));
        using (var big = Upload(Png(3 * 1024 * 1024), "big.png", "delivery-photo"))
        {
            using var refused = await admin.PostAsync(Files, big);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        }

        var viewer = await StaffWithAsync("goods_receipts:view");
        using (var form = Upload(TestImages.Noise(40, 40), "photo.png", "delivery-photo"))
        {
            using var refused = await viewer.PostAsync(Files, form);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        using (var refused = await Receive(viewer, order, Line(line, 1)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        var receipt = await ExpectAsync(PostKeyedAsync(admin, new { purchaseOrderId = IdOf(order), photoFileIds = new[] { photo }, lines = new[] { Line(line, 1) } }), HttpStatusCode.Created);
        var path = $"{Receipts}/{IdOf(receipt)}";
        var more = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            more.Add(await PhotoAsync(admin, TestImages.Noise(30 + i, 30)));
        }

        var nine = await ExpectAsync(PostAsync(admin, $"{path}/photos", new { fileIds = more.Take(9) }), HttpStatusCode.OK);
        Assert.Equal(10, nine.GetProperty("photos").GetArrayLength());
        await ExpectProblemAsync(PostAsync(admin, $"{path}/photos", new { fileIds = new[] { more[9] } }), 422, "too-many-photos");
        // The same photo again on its own receipt changes nothing; on another receipt it is in use.
        await ExpectAsync(PostAsync(admin, $"{path}/photos", new { fileIds = new[] { photo } }), HttpStatusCode.OK);
        var second = await ReceivedAsync(admin, order, Line(line, 1));
        await ExpectProblemAsync(PostAsync(admin, $"{Receipts}/{IdOf(second)}/photos", new { fileIds = new[] { photo } }), 422, "image-in-use");
        await ExpectProblemAsync(PostKeyedAsync(admin, new { purchaseOrderId = IdOf(order), photoFileIds = new[] { photo }, lines = new[] { Line(line, 1) } }), 422, "image-in-use");

        var other = await AsAsync(ChitraId);
        var foreign = await PhotoAsync(other, TestImages.Noise(31, 31));
        await ExpectProblemAsync(other.GetAsync(path), 404, "not-found");
        await ExpectProblemAsync(PostAsync(other, $"{path}/photos", new { fileIds = new[] { foreign } }), 404, "not-found");
        await ExpectProblemAsync(PostAsync(admin, $"{path}/photos", new { fileIds = new[] { foreign } }), 404, "not-found");
        await ExpectProblemAsync(Receive(other, order, Line(line, 1)), 404, "not-found");
        Assert.Empty(await ItemsAsync(other, Receipts));

        // The clean-up keeps what a receipt shows.
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddHours(25);
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(OrphanFileCleanupJob.JobName, CancellationToken.None));
        Assert.Equal("10 0", await ScalarAsync(
            $"select (select count(*) from files f join goods_receipt_photos p on p.file_id = f.id)::text || ' ' || (select count(*) from files where id = '{more[9]}')::text"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-178")]
    public async Task APhotoThatGrowsWhenWrittenAgain_IsStoredWithinTheUploadLimit()
    {
        var admin = await AsAsync(AshaId);
        var upload = TestImages.BitNoise(4080, 4080);
        Assert.InRange(upload.Length, 1, FileService.MaxImageBytes);

        var photo = await PhotoAsync(admin, upload);

        using var response = await admin.GetAsync($"{Files}/{photo}");
        var stored = await response.Content.ReadAsByteArrayAsync();
        Assert.InRange(stored.Length, 1, FileService.MaxImageBytes);
        // Smaller than sent: the full size did not fit, so it was scaled down (the width is in the PNG header).
        Assert.InRange(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(stored.AsSpan(16)), 1, 4079);
        Assert.Equal(stored.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), await ScalarAsync($"select size_bytes::text from files where id = '{photo}'"));
    }

    private static async Task<JsonElement> ProblemAsync(Task<HttpResponseMessage> send, int status, string code)
    {
        using var response = await send;
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((status, code), ((int)response.StatusCode, Str(body, "code")));
        return body;
    }

    private static async Task<(Guid Supplier, Guid Item)> SupplierAndMaterialAsync(HttpClient admin)
    {
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills", stateCode = "24" }));
        return (supplier, await RawMaterialAsync(admin));
    }

    /// <summary>A purchase order made and submitted by the Company Admin, so approved.</summary>
    private static async Task<JsonElement> ApprovedAsync(HttpClient admin, Guid supplier, params (Guid Item, decimal Quantity, decimal Rate)[] lines)
    {
        var draft = await ExpectAsync(
            PostAsync(admin, Orders, new { supplierId = supplier, lines = lines.Select(l => new { stockItemId = l.Item, quantity = l.Quantity, rate = l.Rate, igstRate = 0 }) }),
            HttpStatusCode.Created);
        return await ExpectAsync(SendWithKeyAsync(admin, $"{Orders}/{IdOf(draft)}/submit", new { version = VersionOf(draft) }, Guid.NewGuid()), HttpStatusCode.OK);
    }

    private static Guid LineId(JsonElement order, int index) => order.GetProperty("lines")[index].GetProperty("id").GetGuid();

    private static object Line(Guid purchaseOrderLineId, decimal quantity) => new { purchaseOrderLineId, quantity };

    private static Task<HttpResponseMessage> PostKeyedAsync(HttpClient client, object body) => SendWithKeyAsync(client, Receipts, body, Guid.NewGuid());

    private static Task<HttpResponseMessage> Receive(HttpClient client, JsonElement order, params object[] lines) =>
        PostKeyedAsync(client, new { purchaseOrderId = IdOf(order), lines });

    private static Task<JsonElement> ReceivedAsync(HttpClient client, JsonElement order, params object[] lines) =>
        ExpectAsync(Receive(client, order, lines), HttpStatusCode.Created);

    private static async Task<Guid> PhotoAsync(HttpClient client, byte[] content)
    {
        using var form = Upload(content, "photo.png", "delivery-photo");
        return IdOf(await ExpectAsync(client.PostAsync(Files, form), HttpStatusCode.Created));
    }
}
