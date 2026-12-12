using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Alerts;
using Kalgee.Application.Common;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Stock;

/// <summary>
/// Raw materials, packing items and labels, stock-in, wastage, alerts, expiry and valuation over the API (TS-018, TS-019, BE-056 to
/// BE-060). Test data only.
/// </summary>
[Trait("Batch", "WB-1.4.3")]
public sealed class StockMasterTests : StockTestBase
{
    private const string Materials = "/v1/raw-materials";
    private const string Packing = "/v1/packing-items";
    private const string Labels = "/v1/labels";
    private const string Receipts = "/v1/stock/receipts";
    private const string Wastage = "/v1/stock/wastage";
    private const string Alerts = "/v1/alerts";
    private const string Valuation = "/v1/stock/valuation";
    private const string Expiry = "/v1/stock/expiry";

    public StockMasterTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-115")]
    public async Task TwoStockIns_GiveTheLatestAndTheWeightedAveragePrice_AndHistoryCannotChange()
    {
        var admin = await AsAsync(AshaId);
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills", stateCode = "24" }));
        var material = await MaterialAsync(admin, "RM-FLOUR");
        var itemId = StockItemOf(material);
        var body = new { stockItemId = itemId, lines = new[] { new { quantity = 10m, unitCost = 50m, supplierId = supplier } } };
        var key = Guid.NewGuid();

        await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddMinutes(1);
        var posted = await ReceiveAsync(admin, itemId, new { quantity = 30m, unitCost = 60m });

        Assert.Equal(40m, posted.GetProperty("onHandQty").GetDecimal());
        Assert.Equal("stock-in", Str(Assert.Single(posted.GetProperty("movements").EnumerateArray()), "source"));
        var history = await ExpectAsync(admin.GetAsync($"{Materials}/{IdOf(material)}/price-history"), HttpStatusCode.OK);
        Assert.Equal((60m, 57.5m, 40m, 2L), (history.GetProperty("latestPrice").GetDecimal(), history.GetProperty("averagePrice").GetDecimal(),
            history.GetProperty("totalQuantity").GetDecimal(), history.GetProperty("totalCount").GetInt64()));
        var first = history.GetProperty("items").EnumerateArray().Last();
        Assert.Equal(("stock-in", "Sample Mills", 50m), (Str(first, "source"), Str(first, "supplierName"), first.GetProperty("unitPrice").GetDecimal()));
        Assert.NotNull(Str(first, "lotNumber"));
        await AssertLedgerAsync(itemId);

        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync("update price_history set unit_price = 1 returning 'x'"));
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync("delete from price_history returning 'x'"));

        // Two lines of one stock-in share a received time: the last line is still the latest price.
        var lines = await MaterialAsync(admin, "RM-SUGAR");
        await ReceiveAsync(admin, StockItemOf(lines), new { quantity = 1m, unitCost = 50m }, new { quantity = 1m, unitCost = 60m });
        var both = await ExpectAsync(admin.GetAsync($"{Materials}/{IdOf(lines)}/price-history"), HttpStatusCode.OK);
        Assert.Equal(60m, both.GetProperty("latestPrice").GetDecimal());

        // Opening stock of a lot item is in the history too.
        var other = await MaterialAsync(admin, "RM-SALT");
        await OpenAsync(admin, StockItemOf(other), new { quantity = 5m, unitCost = 8m });
        var opening = await ExpectAsync(admin.GetAsync($"{Materials}/{IdOf(other)}/price-history"), HttpStatusCode.OK);
        Assert.Equal("opening", Str(Assert.Single(opening.GetProperty("items").EnumerateArray()), "source"));

        // Finished goods come in as batches, never through stock-in.
        var (_, _, finished) = await ProductAsync(admin: admin);
        await ExpectProblemAsync(PostAsync(admin, Receipts, new { stockItemId = finished, lines = new[] { Batch(1) } }), 422, "item-type-not-allowed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-116")]
    public async Task PackingStock_MovesThroughTheLedger_AndLocksTheUnit()
    {
        var admin = await AsAsync(AshaId);
        var unitId = await UnitIdAsync(admin, 0);
        var packing = await CreateAsync(admin, Packing, new { name = "Carton 12", kind = "carton", unitId, price = 14 });
        var itemId = StockItemOf(packing);
        Assert.False(packing.GetProperty("unitLocked").GetBoolean());

        await ReceiveAsync(admin, itemId, new { quantity = 100m, unitCost = 14m });
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 10), HttpStatusCode.Created);

        Assert.Equal(90m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);
        var listed = Assert.Single(await ItemsAsync(admin, $"{Packing}?kind=carton&q=cart"));
        Assert.Equal((90m, true, "carton"), (listed.GetProperty("onHandQty").GetDecimal(), listed.GetProperty("unitLocked").GetBoolean(), Str(listed, "kind")));
        Assert.Empty(await ItemsAsync(admin, $"{Packing}?kind=box"));
        var movements = await ItemsAsync(admin, ItemPath(itemId) + "/movements");
        Assert.Equal(["adjustment", "stock-in"], movements.Select(m => Str(m, "source")));

        var otherUnit = await UnitIdAsync(admin, 3);
        await ExpectProblemAsync(
            admin.PutAsJsonAsync($"{Packing}/{IdOf(packing)}", new { name = "Carton 12", kind = "carton", unitId = otherUnit, version = VersionOf(listed) }),
            422,
            "unit-locked");
    }

    [Fact]
    [Trait("Scenario", "BE-T-117")]
    public async Task MisprintedLabelsAndSpoiledMaterial_LeaveStockAsWastage()
    {
        var (admin, product, _) = await ProductAsync();
        var label = await LabelAsync(admin, IdOf(product), await UnitIdAsync(admin, 0));
        var labels = StockItemOf(label);
        await ReceiveAsync(admin, labels, new { quantity = 100m, unitCost = 1m });
        var material = await RawMaterialAsync(admin);
        await ReceiveAsync(admin, material, new { quantity = 12m, unitCost = 40m });

        var misprint = await ExpectAsync(WasteAsync(admin, labels, "misprint", 20, "Wrong colour"), HttpStatusCode.Created);
        await ExpectAsync(WasteAsync(admin, material, "spoilage", 5), HttpStatusCode.Created);

        Assert.Equal(("wastage", "misprint", "applied"), (Str(misprint, "kind"), Str(misprint, "wastageReason"), Str(misprint, "status")));
        Assert.Equal(80m, await OnHandAsync(admin, labels));
        Assert.Equal(7m, await OnHandAsync(admin, material));
        await AssertLedgerAsync(labels);
        await AssertLedgerAsync(material);
        var listed = Assert.Single(await ItemsAsync(admin, $"{Wastage}?itemType=label"));
        Assert.Equal(("misprint", 20m, 20m, "Wrong colour"), (Str(listed, "reason"), listed.GetProperty("quantity").GetDecimal(), listed.GetProperty("value").GetDecimal(), Str(listed, "note")));
        Assert.Equal(2, (await ItemsAsync(admin, Wastage)).Count);
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from stock_movements where stock_item_id = '{material}' and movement_source = 'wastage' and qty_delta = -5"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-118")]
    public async Task TheJob_RaisesOneAlertPerCondition_HoweverOftenItRuns()
    {
        var (admin, _, finished) = await ProductAsync();
        var material = await RawMaterialAsync(admin);
        await ReceiveAsync(admin, material, new { quantity = 9m, unitCost = 5m });
        await SetThresholdsAsync(admin, material, 10);
        await OpenAsync(admin, finished, Batch(4, expiry: Today(15)));
        var packing = StockItemOf(await CreateAsync(admin, Packing, new { name = "Pouch", kind = "pouch", unitId = await UnitIdAsync(admin, 0) }));
        await SetThresholdsAsync(admin, packing, 50);

        await RunAlertsAsync();
        await RunAlertsAsync();

        var alerts = await ItemsAsync(admin, Alerts);
        Assert.Equal(3, alerts.Count);
        var low = Assert.Single(alerts, a => a.GetProperty("stockItemId").GetGuid() == material);
        Assert.Equal(("low-stock", "open", 9m, 10m), (Str(low, "kind"), Str(low, "status"), low.GetProperty("onHandQty").GetDecimal(), low.GetProperty("minStockQty").GetDecimal()));
        var expiring = Assert.Single(alerts, a => a.GetProperty("stockItemId").GetGuid() == finished);
        Assert.Equal(("expiry", 15, Today(15)), (Str(expiring, "kind"), expiring.GetProperty("thresholdDays").GetInt32(), Str(expiring, "expiryDate")));
        var empty = Assert.Single(await ItemsAsync(admin, $"{Alerts}?itemType=packing"));
        Assert.Equal("low-stock", Str(empty, "kind"));
        Assert.Equal(2, (await ItemsAsync(admin, $"{Alerts}?kind=low-stock")).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-119")]
    public async Task Valuation_IsAtCostAndAtSellingPrice()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, new { quantity = 10m, unitCost = 50m, expiryDate = "2030-12-31", sellingPrice = 80m });

        var value = await ExpectAsync(admin.GetAsync(Valuation), HttpStatusCode.OK);

        Assert.Equal((500m, 800m), (value.GetProperty("totalAtCost").GetDecimal(), value.GetProperty("totalAtSelling").GetDecimal()));
        var item = Assert.Single(value.GetProperty("items").EnumerateArray());
        Assert.Equal((500m, 800m, 10m), (item.GetProperty("valueAtCost").GetDecimal(), item.GetProperty("valueAtSelling").GetDecimal(), item.GetProperty("onHandQty").GetDecimal()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-160")]
    public async Task Masters_AreUnique_HaveALotStockRow_AndBelongToOneCompany()
    {
        var (admin, product, _) = await ProductAsync();
        var unitId = await UnitIdAsync(admin, 0);
        var material = await MaterialAsync(admin, "RM-OIL");
        var packing = await CreateAsync(admin, Packing, new { name = "Bottle 1 L", kind = "bottle", unitId });
        var label = await LabelAsync(admin, IdOf(product), unitId);

        await ExpectProblemAsync(PostAsync(admin, Materials, new { code = "rm-oil", name = "Other", unitId }), 409, "code-taken");
        await ExpectProblemAsync(PostAsync(admin, Packing, new { name = "bottle 1 l", kind = "cap", unitId }), 409, "name-taken");
        await ExpectProblemAsync(PostAsync(admin, Labels, new { name = "Again", productId = IdOf(product), size = "500 G", language = "english", unitId }), 409, "label-exists");
        await ExpectInvalidAsync(PostAsync(admin, Materials, new { code = "has space", name = "x", unitId }), "code");

        foreach (var master in new[] { material, packing, label })
        {
            Assert.Equal("lot", await ScalarAsync($"select holding_kind from stock_items where id = '{StockItemOf(master)}'"));
        }

        // A master keeps its unit and category in use, and a product its labels.
        var category = await CategoryAsync(admin, "Oils");
        var updated = await ExpectAsync(
            admin.PutAsJsonAsync($"{Materials}/{IdOf(material)}", new { code = "RM-OIL", name = "Groundnut oil", unitId = material.GetProperty("unitId").GetGuid(), categoryId = category, standardPrice = 150, version = VersionOf(material) }),
            HttpStatusCode.OK);
        Assert.Equal(("Groundnut oil", "Oils"), (Str(updated, "name"), Str(updated, "categoryName")));
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/categories/{category}"), 422, "category-in-use");
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/units/{material.GetProperty("unitId").GetGuid()}"), 422, "unit-in-use");
        using (var deleted = await admin.DeleteAsync($"{Products}/{IdOf(product)}"))
        {
            Assert.False(deleted.IsSuccessStatusCode, "A product with labels was deleted.");
        }

        // Another company reaches none of them.
        var other = await AsAsync(ChitraId);
        var otherUnit = await UnitAsync(other, "pcs");
        await ExpectAsync(other.PutAsJsonAsync($"{Materials}/{IdOf(material)}", new { code = "X", name = "x", unitId = otherUnit, version = 0 }), HttpStatusCode.NotFound);
        await ExpectAsync(other.PutAsJsonAsync($"{Packing}/{IdOf(packing)}", new { name = "x", kind = "box", unitId = otherUnit, version = 0 }), HttpStatusCode.NotFound);
        await ExpectAsync(other.PutAsJsonAsync($"{Labels}/{IdOf(label)}", new { name = "x", productId = IdOf(product), size = "1", language = "x", unitId = otherUnit, version = 0 }), HttpStatusCode.NotFound);
        await ExpectAsync(other.GetAsync($"{Materials}/{IdOf(material)}/price-history"), HttpStatusCode.NotFound);
        await ExpectAsync(PostAsync(other, Labels, new { name = "x", productId = IdOf(product), size = "1", language = "x", unitId = otherUnit }), HttpStatusCode.NotFound);
        Assert.Empty(await ItemsAsync(other, Materials));
        Assert.Empty(await ItemsAsync(other, Labels));
    }

    [Fact]
    [Trait("Scenario", "BE-T-160")]
    public async Task ALabelDesign_MayBeAPdfUpTo5Mb_AndIsOnlyDownloaded()
    {
        var (admin, product, _) = await ProductAsync();

        using var pdfForm = Upload(Pdf(4 * 1024 * 1024), "design.pdf", "label-design");
        var pdf = await ExpectAsync(admin.PostAsync(Files, pdfForm), HttpStatusCode.Created);
        Assert.Equal("application/pdf", Str(pdf, "contentType"));
        using (var download = await admin.GetAsync($"{Files}/{IdOf(pdf)}"))
        {
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        }

        var executable = new byte[2048];
        executable[0] = (byte)'M';
        executable[1] = (byte)'Z';
        using var exeForm = Upload(executable, "design.pdf", "label-design");
        await ExpectProblemAsync(admin.PostAsync(Files, exeForm), 415, "unsupported-media-type");
        using var bigImage = Upload(Png(3 * 1024 * 1024), "design.png", "label-design");
        await ExpectProblemAsync(admin.PostAsync(Files, bigImage), 413, "payload-too-large");
        using var bigPdf = Upload(Pdf((5 * 1024 * 1024) + 1), "design.pdf", "label-design");
        await ExpectProblemAsync(admin.PostAsync(Files, bigPdf), 413, "payload-too-large");
        using var pdfAvatar = Upload(Pdf(1024), "me.pdf");
        await ExpectProblemAsync(admin.PostAsync(Files, pdfAvatar), 415, "unsupported-media-type");

        var viewer = await StaffWithAsync("labels:view");
        using var refused = Upload(Pdf(1024), "design.pdf", "label-design");
        await ExpectAsync(viewer.PostAsync(Files, refused), HttpStatusCode.Forbidden);

        var label = await CreateAsync(admin, Labels, new
        {
            name = "Front",
            productId = IdOf(product),
            size = "1 kg",
            language = "Hindi",
            unitId = await UnitIdAsync(admin, 0),
            designFileId = IdOf(pdf),
        });
        Assert.Equal("design.pdf", Str(label.GetProperty("designFile"), "originalName"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-161")]
    public async Task Wastage_UsesTheApprovalPath_AndNeverGoesBelowZero()
    {
        var admin = await AsAsync(AshaId);
        var material = await RawMaterialAsync(admin);
        await ReceiveAsync(admin, material, new { quantity = 100m, unitCost = 200m });
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        await ExpectInvalidAsync(WasteAsync(staff, material, "misprint", 1), "reason");

        var waiting = await ExpectAsync(WasteAsync(staff, material, "spoilage", 60), HttpStatusCode.Accepted);
        Assert.Equal(("pending-approval", 12000m), (Str(waiting, "status"), waiting.GetProperty("value").GetDecimal()));
        Assert.Equal(100m, await OnHandAsync(admin, material));
        var request = Assert.Single(await ItemsAsync(admin, $"{Approvals}?status=pending"));
        Assert.Equal("stock-wastage", Str(request, "requestType"));
        await ExpectAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), HttpStatusCode.OK);

        Assert.Equal(40m, await OnHandAsync(admin, material));
        var entry = Assert.Single(await ItemsAsync(admin, $"{Wastage}?reason=spoilage&itemType=raw-material"));
        Assert.Equal((60m, 12000m, 200m), (entry.GetProperty("quantity").GetDecimal(), entry.GetProperty("value").GetDecimal(), entry.GetProperty("unitCost").GetDecimal()));
        Assert.NotNull(Str(entry, "recordedByName"));
        Assert.Empty(await ItemsAsync(admin, $"{Wastage}?reason=damage"));

        await ExpectProblemAsync(WasteAsync(admin, material, "damage", 41), 422, "insufficient-stock");
        Assert.Equal(40m, await OnHandAsync(admin, material));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-162")]
    public async Task Alerts_ResolveAndReturn_RaiseEachThresholdOnce_AndStayInTheirCompany()
    {
        var (admin, _, finished) = await ProductAsync();
        var start = Factory.Clock.UtcNow;
        await OpenAsync(admin, finished, Batch(4, expiry: Today(40)));
        var material = await RawMaterialAsync(admin);
        await ReceiveAsync(admin, material, new { quantity = 9m, unitCost = 5m });
        await SetThresholdsAsync(admin, material, 10);

        await RunAlertsAsync();
        var low = Assert.Single(await ItemsAsync(admin, Alerts));

        // One notification per admin and company date; a second run the same day adds none (TS-019 step 2c).
        const string notices = "select count(*)::text || ':' || coalesce(min(link), '') from notifications where type = 'stock-alerts'";
        var first = await ScalarAsync(notices);
        Assert.EndsWith(":/alerts", first?.ToString(), StringComparison.Ordinal);
        await RunAlertsAsync();
        Assert.Equal(first, await ScalarAsync(notices));

        var acknowledged = await ExpectAsync(admin.PostAsync($"{Alerts}/{IdOf(low)}/acknowledge", null), HttpStatusCode.OK);
        Assert.Equal(("acknowledged", "Asha Admin"), (Str(acknowledged, "status"), Str(acknowledged, "acknowledgedByName")));
        await ExpectAsync(admin.PostAsync($"{Alerts}/{IdOf(low)}/acknowledge", null), HttpStatusCode.OK);
        Assert.Single(await ItemsAsync(admin, Alerts));
        Assert.Single(await AuditRowsAsync(), a => a.Action == "alert-acknowledged" && a.EntityId == IdOf(low));

        var other = await AsAsync(ChitraId);
        Assert.Empty(await ItemsAsync(other, $"{Alerts}?status=all"));
        await ExpectAsync(other.PostAsync($"{Alerts}/{IdOf(low)}/acknowledge", null), HttpStatusCode.NotFound);

        // Restocked, then low again: the old alert is resolved and a new one raised.
        await ReceiveAsync(admin, material, new { quantity = 5m, unitCost = 5m });
        await RunAlertsAsync();
        Assert.Empty(await ItemsAsync(admin, Alerts));
        await ExpectAsync(AdjustAsync(admin, material, "reduce", 5), HttpStatusCode.Created);
        await RunAlertsAsync();
        Assert.Equal("open", Str(Assert.Single(await ItemsAsync(admin, Alerts)), "status"));
        Assert.Single(await ItemsAsync(admin, $"{Alerts}?status=resolved"));

        // 40 days before expiry nothing; then 20, 12 and 1 day after, each its own threshold, once.
        foreach (var days in new[] { 20, 28, 41 })
        {
            Factory.Clock.UtcNow = start.AddDays(days);
            await RunAlertsAsync();
            await RunAlertsAsync();
        }

        Assert.Equal("30,15,0", await ScalarAsync("select string_agg(threshold_days::text, ',' order by raised_at) from alerts where kind = 'expiry'"));
        Assert.Equal("2", await ScalarAsync("select count(*)::text from alerts where kind = 'low-stock'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-164")]
    public async Task ValuationAndExpiryViews_CoverLotsAndBatches_AndThresholdsFollowTheUnit()
    {
        var (admin, _, finished) = await ProductAsync();
        var material = await RawMaterialAsync(admin);
        await ReceiveAsync(admin, material, new { quantity = 10m, unitCost = 50m, expiryDate = Today(5) });

        var raw = await ExpectAsync(admin.GetAsync(Valuation + "?itemType=raw-material"), HttpStatusCode.OK);
        Assert.Equal(500m, raw.GetProperty("totalAtCost").GetDecimal());
        Assert.True(IsNull(raw, "totalAtSelling"));
        Assert.True(IsNull(Assert.Single(raw.GetProperty("items").EnumerateArray()), "valueAtSelling"));

        // A batch made without a selling price takes the product's (95).
        await OpenAsync(admin, finished, Batch(2, unitCost: 10, expiry: Today(20)), Batch(3, unitCost: 10, expiry: Today(200)));
        var value = await ExpectAsync(admin.GetAsync(Valuation), HttpStatusCode.OK);
        Assert.Equal((550m, 475m), (value.GetProperty("totalAtCost").GetDecimal(), value.GetProperty("totalAtSelling").GetDecimal()));
        Assert.Equal(2, value.GetProperty("totals").GetArrayLength());

        // Ten days on, the lot is five days past its date.
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(10);
        admin = await AsAsync(AshaId);
        var expiring = await ItemsAsync(admin, Expiry);
        Assert.Equal([-5, 10], expiring.Select(e => e.GetProperty("daysToExpiry").GetInt32()));
        Assert.Equal((500m, "raw-material"), (expiring[0].GetProperty("valueAtCost").GetDecimal(), Str(expiring[0], "itemType")));
        Assert.Single(await ItemsAsync(admin, Expiry + "?includeExpired=false"));
        Assert.Equal(3, (await ItemsAsync(admin, Expiry + "?withinDays=366")).Count);
        await ExpectInvalidAsync(admin.GetAsync(Expiry + "?withinDays=0"), "withinDays");

        var item = await ItemAsync(admin, finished);
        await ExpectInvalidAsync(
            admin.PutAsJsonAsync($"{ItemPath(finished)}/thresholds", new { minStockQty = 1.25m, reorderQty = 5, version = VersionOf(item) }),
            "minStockQty");
    }

    private static bool IsNull(JsonElement item, string property) => !item.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null;

    private static byte[] Pdf(int size)
    {
        var bytes = new byte[size];
        "%PDF-1.7"u8.CopyTo(bytes);
        return bytes;
    }

    private static Guid StockItemOf(JsonElement master) => master.GetProperty("stockItemId").GetGuid();

    private static async Task<JsonElement> MaterialAsync(HttpClient admin, string code) =>
        await CreateAsync(admin, Materials, new { code, name = "Material " + code, unitId = await UnitIdAsync(admin, 3) });

    private static Task<JsonElement> LabelAsync(HttpClient admin, Guid productId, Guid unitId) =>
        CreateAsync(admin, Labels, new { name = "Front label", productId, size = "500 g", language = "English", unitId });

    private static Task<JsonElement> ReceiveAsync(HttpClient client, Guid stockItemId, params object[] lines) =>
        ExpectAsync(PostAsync(client, Receipts, new { stockItemId, lines }), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> WasteAsync(HttpClient client, Guid stockItemId, string reason, decimal quantity, string? note = null) =>
        PostAsync(client, Wastage, new { stockItemId, reason, quantity, note });

    private static async Task SetThresholdsAsync(HttpClient client, Guid stockItemId, decimal minimum)
    {
        var item = await ItemAsync(client, stockItemId);
        var saved = await ExpectAsync(
            client.PutAsJsonAsync($"{ItemPath(stockItemId)}/thresholds", new { minStockQty = minimum, reorderQty = minimum, version = VersionOf(item) }),
            HttpStatusCode.OK);
        Assert.Equal(minimum, saved.GetProperty("minStockQty").GetDecimal());
    }

    /// <summary>A date so many days after the fake clock's today (10:00 UTC is the same date in India).</summary>
    private string Today(int plusDays) => DateOnly.FromDateTime(Factory.Clock.UtcNow.UtcDateTime).AddDays(plusDays).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task RunAlertsAsync() =>
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(StockAlertJob.JobName, CancellationToken.None));
}
