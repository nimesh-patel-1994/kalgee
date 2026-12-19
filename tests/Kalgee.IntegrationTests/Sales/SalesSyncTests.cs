using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>The offline invoice upload of a phone: order, conflicts, replay, device time limits, races and access (TS-032 step 8, REQ-146). Test data only.</summary>
[Trait("Batch", "WB-2.2.3")]
public sealed class SalesSyncTests : SalesTestBase
{
    public SalesSyncTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    private DateTimeOffset Device(TimeSpan fromNow) => Factory.Clock.UtcNow + fromNow;

    private static List<JsonElement> ResultsOf(JsonElement response) => [.. response.GetProperty("results").EnumerateArray()];

    private static (string Result, string? Number, string? Code) Summary(JsonElement result) =>
        (Str(result, "result")!, Str(result, "number"), Str(result, "code"));

    private static Task<JsonElement> UploadedAsync(HttpClient client, params object[] items) => ExpectAsync(SyncAsync(client, items), HttpStatusCode.OK);

    [Fact]
    [Trait("Scenario", "BE-T-216")]
    public async Task AQueueOfThree_GivesTwoNumbersAndAConflict_AndTheSameUploadAgainChangesNothing()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-1", Held("B1", 5));
        var device = Device(TimeSpan.FromMinutes(-30));
        var (c1, c2, c3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        object[] queue =
        [
            Queued(c1, Bill(Line(goods.ProductId, 2)), device, "DEV-1"),
            Queued(c2, Bill(Line(goods.ProductId, 4)), device.AddMinutes(1), "DEV-2"),
            Queued(c3, Bill(Line(goods.ProductId, 3)), device.AddMinutes(2), "DEV-3"),
        ];

        var results = ResultsOf(await UploadedAsync(admin, queue));

        Assert.Equal(
            [("accepted", "INV/2627/00001", null), ("conflict", null, "insufficient-stock"), ("accepted", "INV/2627/00002", null)],
            results.Select(Summary));
        Assert.Equal([c1, c2, c3], results.Select(r => r.GetProperty("clientId").GetGuid()));
        var conflict = results[1].GetProperty("problem");
        Assert.Equal((422, "insufficient-stock", 3m), (conflict.GetProperty("status").GetInt32(), Str(conflict, "code"), Dec(conflict, "available")));
        Assert.Equal(2, await CountAsync("sales_invoices"));

        // The phone's own time and number are kept beside the server's.
        var read = await GetAsync(admin, $"{Invoices}/{results[0].GetProperty("salesInvoiceId").GetGuid()}");
        Assert.Equal(("sync", "DEV-1", "INV/2627/00001"), (Str(read, "source"), Str(read, "provisionalNumber"), Str(read, "number")));
        Assert.Equal(device, read.GetProperty("deviceCreatedAt").GetDateTimeOffset());
        Assert.Equal(Factory.Clock.UtcNow, read.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(device, results[0].GetProperty("deviceCreatedAt").GetDateTimeOffset());
        Assert.Equal(Factory.Clock.UtcNow, results[0].GetProperty("createdAt").GetDateTimeOffset());
        Assert.Contains(await ItemsAsync(admin, Invoices), i => Str(i, "source") == "sync");

        // The same upload again: the accepted ones answer as before, nothing is made twice, the conflict is still a conflict.
        var again = ResultsOf(await UploadedAsync(admin, queue));
        Assert.Equal(results.Select(Summary), again.Select(Summary));
        Assert.Equal((results[0].GetProperty("salesInvoiceId").GetGuid(), results[2].GetProperty("salesInvoiceId").GetGuid()), (again[0].GetProperty("salesInvoiceId").GetGuid(), again[2].GetProperty("salesInvoiceId").GetGuid()));
        Assert.Equal((2, 2), (await CountAsync("sales_invoices"), await CountAsync("sales_invoices where client_id is not null")));
        Assert.Equal(0m, await OnHandAsync(admin, goods.StockItemId));
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-216")]
    public async Task TheDeviceTime_IsKeptWithinItsLimits_AndNeverBecomesTheServerTimeOrANumber()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-2", Held("B1", 50));
        await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));

        var results = ResultsOf(await UploadedAsync(
            admin,
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(6))),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(-TimeSpan.FromDays(8))),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(4))),
            // Yesterday for the company, older than the invoice made online, and a lying invoice body.
            Queued(
                Guid.NewGuid(),
                With(With(With(Bill(Line(goods.ProductId, 1)), "invoiceDate", "2020-01-01"), "deviceCreatedAt", "2020-01-01T00:00:00Z"), "grandTotal", 1),
                Device(-TimeSpan.FromHours(26)))));

        Assert.Equal(
            [("rejected", null, "device-time-out-of-range"), ("rejected", null, "device-time-out-of-range"), ("accepted", "INV/2627/00002", null), ("accepted", "INV/2627/00003", null)],
            results.Select(Summary));
        Assert.Equal(400, results[0].GetProperty("problem").GetProperty("status").GetInt32());
        var late = await GetAsync(admin, $"{Invoices}/{results[3].GetProperty("salesInvoiceId").GetGuid()}");
        Assert.Equal(("2026-11-14", "sync"), (Str(late, "invoiceDate"), Str(late, "source")));
        Assert.Equal(Device(-TimeSpan.FromHours(26)), late.GetProperty("deviceCreatedAt").GetDateTimeOffset());
        Assert.NotEqual(1m, Dec(late, "grandTotal"));
        Assert.Equal("2026-11-15", Str(await GetAsync(admin, $"{Invoices}/{results[2].GetProperty("salesInvoiceId").GetGuid()}"), "invoiceDate"));
        Assert.Equal(3, await CountAsync("sales_invoices"));

        // The whole request is refused for its shape, and nothing of it is made.
        await RefusedAsync(SyncAsync(admin, Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(-1)), kind: "stock-scan")), 400, "malformed-request");
        await RefusedAsync(SyncAsync(admin), 400, "validation-failed");
        await RefusedAsync(SyncAsync(admin, [.. Enumerable.Range(0, 51).Select(_ => Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(-1))))]), 400, "validation-failed");
        await RefusedAsync(SyncAsync(admin, Queued(Guid.Empty, Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(-1)))), 400, "validation-failed");
        await RefusedAsync(SyncAsync(admin, Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), Device(TimeSpan.FromMinutes(-1)), new string('P', 31))), 400, "validation-failed");
        using (var noTime = await admin.PostAsync(SyncUrl, new StringContent(
            $$$"""{"items":[{"kind":"sales-invoice","clientId":"{{{Guid.NewGuid()}}}","invoice":{"billType":"cash","lines":[{"productId":"{{{goods.ProductId}}}","quantity":1}]}}]}""",
            System.Text.Encoding.UTF8,
            "application/json")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noTime.StatusCode);
        }

        Assert.Equal(3, await CountAsync("sales_invoices"));
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-216")]
    public async Task AnItemThatIsRefused_NeverTouchesTheOthers_AndIsAConflictOnlyWhenTheStockOrPriceChanged()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-3", Held("B1", 50));
        var customer = IdOf(await CustomerAsync(admin));
        var device = Device(TimeSpan.FromMinutes(-5));

        var results = ResultsOf(await UploadedAsync(
            admin,
            Queued(Guid.NewGuid(), With(Bill(Line(goods.ProductId, 1)), "payment", new { mode = "upi", reference = "UTR-9" }), device),
            Queued(Guid.NewGuid(), Bill(Line(Guid.NewGuid(), 1)), device),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1, rate: 1000)), device),
            Queued(Guid.NewGuid(), With(Bill(Line(goods.ProductId, 1)), "billType", "credit"), device),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, -1)), device),
            Queued(Guid.NewGuid(), With(CreditBill(customer, Line(goods.ProductId, 1)), "payment", new { mode = "cash" }), device),
            Queued(Guid.NewGuid(), CreditBill(customer, Line(goods.ProductId, 2)), device)));

        Assert.Equal(
            [
                ("accepted", "INV/2627/00001", null),
                ("rejected", null, "not-found"),
                ("conflict", null, "price-above-mrp"),
                ("rejected", null, "customer-required"),
                ("rejected", null, "validation-failed"),
                ("rejected", null, "payment-not-allowed"),
                ("accepted", "INV/2627/00002", null),
            ],
            results.Select(Summary));
        Assert.Equal(404, results[1].GetProperty("problem").GetProperty("status").GetInt32());
        Assert.Contains(results[4].GetProperty("problem").GetProperty("errors").EnumerateObject(), e => e.Name.StartsWith("invoice.lines[0]", StringComparison.Ordinal));

        // Two invoices, their stock, and the automatic receipt of the cash bill with the mode the phone named.
        Assert.Equal((2, 1), (await CountAsync("sales_invoices"), await CountAsync("customer_receipts")));
        Assert.Equal(47m, await OnHandAsync(admin, goods.StockItemId));
        var receipt = Assert.Single(await ItemsAsync(admin, Receipts));
        Assert.Equal(("upi", "UTR-9", "RCT/2627/00001"), (Str(receipt, "mode"), Str(receipt, "reference"), Str(receipt, "number")));
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-216")]
    public async Task ABatchThatExpiredSinceTheBill_IsAConflict_AndAnotherBatchStillSells()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-4", Held("OLD", 5, "2026-11-20"), Held("NEW", 5, "2030-12-31"));
        SetDay(2026, 11, 25);
        admin = await AsAsync(AshaId);
        var device = Device(TimeSpan.FromHours(-1));

        var results = ResultsOf(await UploadedAsync(
            admin,
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1, goods.Batches["OLD"])), device),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), device)));

        Assert.Equal([("conflict", null, "batch-expired"), ("accepted", "INV/2627/00001", null)], results.Select(Summary));
        var sold = await GetAsync(admin, $"{Invoices}/{results[1].GetProperty("salesInvoiceId").GetGuid()}");
        Assert.Equal("NEW", Str(Lines(sold)[0], "batchNumber"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-216")]
    public async Task AStockLockHeldByAnotherRequest_IsTheResultOfThatItem_AndTheOthersAndTheResendGoThrough()
    {
        var admin = await AsAsync(AshaId);
        var held = await GoodsAsync(admin, "SY-8", Held("B1", 10));
        var free = await GoodsAsync(admin, "SY-9", Held("B1", 10));
        var device = Device(TimeSpan.FromMinutes(-2));
        var (busyId, freeId) = (Guid.NewGuid(), Guid.NewGuid());
        object[] queue = [Queued(busyId, Bill(Line(held.ProductId, 1)), device), Queued(freeId, Bill(Line(free.ProductId, 1)), device)];

        List<JsonElement> results;
        await using (var holder = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString)))
        {
            await holder.OpenAsync();
            await using var transaction = await holder.BeginTransactionAsync();
            await using (var lockRow = new NpgsqlCommand($"select id from stock_items where id = '{held.StockItemId}' for update", holder, transaction))
            {
                await lockRow.ExecuteScalarAsync();
            }

            results = ResultsOf(await UploadedAsync(admin, queue));
            await transaction.RollbackAsync();
        }

        Assert.Equal([("rejected", null, "stock-busy"), ("accepted", "INV/2627/00001", null)], results.Select(Summary));
        Assert.Equal(409, results[0].GetProperty("problem").GetProperty("status").GetInt32());
        Assert.Equal(1, await CountAsync("sales_invoices"));
        Assert.Equal(10m, await OnHandAsync(admin, held.StockItemId));

        // Sent again once the lock is gone: the first goes through and the second answers as before.
        var again = ResultsOf(await UploadedAsync(admin, queue));
        Assert.Equal([("accepted", "INV/2627/00002", null), ("accepted", "INV/2627/00001", null)], again.Select(Summary));
        Assert.Equal(2, await CountAsync("sales_invoices"));
        Assert.Equal(9m, await OnHandAsync(admin, held.StockItemId));
        await AssertLedgerAsync(held.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-217")]
    public async Task TwoUploadsOfOneClientId_AtOnce_MakeOneInvoice_AndBothGetItsResult()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-5", Held("B1", 100));
        var device = Device(TimeSpan.FromMinutes(-2));

        for (var i = 0; i < 25; i++)
        {
            var clientId = Guid.NewGuid();
            var responses = await TogetherAsync(_ => SyncAsync(admin, Queued(clientId, Bill(Line(goods.ProductId, 1)), device)));
            var bodies = new List<JsonElement>();
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                bodies.Add(Assert.Single(ResultsOf(JsonElement.Parse(await response.Content.ReadAsStringAsync()))));
                response.Dispose();
            }

            Assert.Equal(["accepted", "accepted"], bodies.Select(b => Str(b, "result")));
            Assert.Equal(bodies[0].GetProperty("salesInvoiceId").GetGuid(), bodies[1].GetProperty("salesInvoiceId").GetGuid());
            Assert.Equal(Str(bodies[0], "number"), Str(bodies[1], "number"));
            Assert.Equal(1, await CountAsync($"sales_invoices where client_id = '{clientId}'"));
        }

        Assert.Equal(25, await CountAsync("sales_invoices"));
        Assert.Equal(75m, await OnHandAsync(admin, goods.StockItemId));
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-217")]
    public async Task TheUpload_NeedsTheCreatePermission_AndAClientIdBelongsToOneCompany()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "SY-6", Held("B1", 20));
        var device = Device(TimeSpan.FromMinutes(-2));
        var clientId = Guid.NewGuid();
        var mine = ResultsOf(await UploadedAsync(admin, Queued(clientId, Bill(Line(goods.ProductId, 1)), device)))[0];

        var viewer = await StaffWithAsync("sales_invoices:view");
        await RefusedAsync(SyncAsync(viewer, Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), device)), 403, "forbidden");
        var receiptsOnly = await StaffWithAsync("customer_receipts:view", "customer_receipts:create");
        await RefusedAsync(SyncAsync(receiptsOnly, Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), device)), 403, "forbidden");
        var seller = await StaffWithAsync("sales_invoices:create");
        Assert.Equal("accepted", Str(ResultsOf(await UploadedAsync(seller, Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), device)))[0], "result"));
        using (var anonymous = await Factory.CreateClient().PostAsJsonAsync(SyncUrl, new { items = Array.Empty<object>() }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        // Another company sends the same client id: it makes its own invoice, and the first company's stays as it was.
        var other = await AsAsync(ChitraId);
        var theirs = await GoodsAsync(other, "SY-7", Held("B1", 20));
        var replayed = ResultsOf(await UploadedAsync(
            other,
            Queued(clientId, Bill(Line(theirs.ProductId, 1)), device),
            Queued(Guid.NewGuid(), Bill(Line(goods.ProductId, 1)), device),
            Queued(Guid.NewGuid(), Bill(Line(theirs.ProductId, 1, goods.Batches["B1"])), device)));
        Assert.Equal(("accepted", "INV/2627/00001"), (Str(replayed[0], "result")!, Str(replayed[0], "number")!));
        Assert.NotEqual(mine.GetProperty("salesInvoiceId").GetGuid(), replayed[0].GetProperty("salesInvoiceId").GetGuid());
        Assert.Equal([("rejected", null, "not-found"), ("rejected", null, "not-found")], replayed.Skip(1).Select(Summary));
        Assert.Equal(2, await CountAsync($"sales_invoices where client_id = '{clientId}'"));
        Assert.Equal(18m, await OnHandAsync(admin, goods.StockItemId));
        Assert.Equal(19m, await OnHandAsync(other, theirs.StockItemId));

        var again = ResultsOf(await UploadedAsync(admin, Queued(clientId, Bill(Line(goods.ProductId, 1)), device)))[0];
        Assert.Equal(mine.GetProperty("salesInvoiceId").GetGuid(), again.GetProperty("salesInvoiceId").GetGuid());
        Assert.Equal(Str(mine, "number"), Str(again, "number"));
        await RefusedAsync(other.GetAsync($"{Invoices}/{mine.GetProperty("salesInvoiceId").GetGuid()}"), 404, "not-found");
    }
}
