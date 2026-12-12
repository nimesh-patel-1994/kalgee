using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Alerts;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Journeys;

/// <summary>
/// MS-1.4 and PH-1 gate integration (TS-020, WB-1.4.4 detail step 1): products and stock as one journey, over HTTP, with the fake
/// clock, the inline import queue and the import file of the demo (<c>docs/demo/data/PH-1</c>). Every name and number is made up.
/// </summary>
[Trait("Batch", "WB-1.4.4")]
public sealed class ProductsAndStockJourneyTests : StockTestBase
{
    private const string Settings = "/v1/company/settings";
    private const string Receipts = "/v1/stock/receipts";

    public ProductsAndStockJourneyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-122")]
    public async Task Journey_AProductIsStocked_Adjusted_Valued_AlertedAndLabelled()
    {
        var admin = await AsAsync(AshaId);
        await SetDefaultsAsync(admin, 6);
        var pcs = await UnitAsync(admin);
        var kg = await UnitAsync(admin, "kg", 3);
        var snacks = await CategoryAsync(admin, "Snacks", "food");
        await CategoryAsync(admin, "General");

        var biscuit = await CreateFoodProductAsync(admin, pcs, snacks);
        var itemId = biscuit.GetProperty("stockItemId").GetGuid();
        await ImportDemoProductsAsync(admin);

        // Only the products on the default follow it.
        await SetDefaultsAsync(admin, 9, VersionOf(await ExpectAsync(admin.GetAsync(TaxDefaults), HttpStatusCode.OK)));
        Assert.Equal((9m, 9m, 18m), RatesOf(await GetProductAsync(admin, IdOf(biscuit))));
        var tin = Assert.Single(await ItemsAsync(admin, $"{Products}?q=TIN-001"));
        Assert.Equal((2.5m, 2.5m, 5m), RatesOf(await GetProductAsync(admin, IdOf(tin))));

        // Opening stock of two batches, the first one to expire 10 days from now.
        await OpenAsync(admin, itemId, Batch(40, 50, Today(10), "B-10"), Batch(40, 50, Today(20), "B-20"));
        Assert.Equal([40m, 40m], await HoldingsAsync(admin, itemId));

        await ReduceWithApprovalAsync(admin, itemId);
        await StockRawMaterialAsync(admin, kg);
        await MisprintLabelsAsync(admin, IdOf(biscuit), pcs);
        await RaiseAlertsAsync(admin, itemId);
        await ValueStockAsync(admin);
        await PrintLabelsAsync(admin, IdOf(biscuit));

        // A role with products:view only sees the products and changes nothing (REQ-001 AC 1 on Products, C-1).
        var viewer = await StaffWithAsync("products:view");
        Assert.Equal(3, (await ItemsAsync(viewer, Products)).Count);
        await GetProductAsync(viewer, IdOf(biscuit));
        await ExpectProblemAsync(viewer.PostAsJsonAsync(Products, Body(pcs, snacks, "NO-1")), 403, "forbidden");
        await ExpectProblemAsync(viewer.PutAsJsonAsync($"{Products}/{IdOf(biscuit)}", Body(pcs, snacks)), 403, "forbidden");
        await ExpectProblemAsync(viewer.DeleteAsync($"{Products}/{IdOf(biscuit)}"), 403, "forbidden");
        await ExpectProblemAsync(viewer.PutAsJsonAsync($"{Products}/{IdOf(biscuit)}/images", new { fileIds = Array.Empty<Guid>(), version = 0 }), 403, "forbidden");

        // The Super Admin's usage of the company counts the real products (REQ-007 AC 2).
        var platform = await AsAsync(SuperAdminId);
        var usage = await ExpectAsync(platform.GetAsync($"/v1/platform/companies/{CompanyA}/usage"), HttpStatusCode.OK);
        Assert.Equal(3, usage.GetProperty("products").GetInt32());
    }

    /// <summary>A Food product needs its compliance fields, a price within the MRP and a real HSN code; then it gets a picture.</summary>
    private static async Task<JsonElement> CreateFoodProductAsync(HttpClient admin, Guid unit, Guid category)
    {
        var body = Body(unit, category, "BIS-001", "Sample Butter Biscuit 200 g");
        body["barcode"] = "2000000000015";
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Products, body), "compliance.ingredients", "compliance.netQuantity");
        body["compliance"] = FoodCompliance();
        body["sellingPrice"] = 105;
        await ExpectProblemAsync(admin.PostAsJsonAsync(Products, body), 422, "price-above-mrp");
        body["sellingPrice"] = 95;
        body["hsnCode"] = "123";
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Products, body), "hsnCode");
        body["hsnCode"] = "2106";
        var product = await CreateProductAsync(admin, body);

        var image = await UploadImageAsync(admin, TestImages.Noise(600, 600));
        return await ExpectAsync(
            admin.PutAsJsonAsync($"{Products}/{IdOf(product)}/images", new { fileIds = new[] { image }, version = VersionOf(product) }), HttpStatusCode.OK);
    }

    /// <summary>The demo file: the row without an HSN code is invalid, is fixed in the preview, and both rows are imported.</summary>
    private static async Task ImportDemoProductsAsync(HttpClient admin)
    {
        var content = DemoFile("products");
        var template = await admin.GetByteArrayAsync("/v1/imports/products/template?format=csv");
        Assert.Equal(FirstLine(template), FirstLine(content));
        var job = await JobAsync(admin, IdOf(await ExpectAsync(SendFileAsync(admin, "products", content, "products.csv"), HttpStatusCode.Created)));
        Assert.Equal((2, 1, 1), Counts(job));
        var invalid = Assert.Single(await RowsAsync(admin, job, "invalid"));
        Assert.Equal([("required", "hsnCode")], ErrorsOf(invalid));

        await ExpectAsync(
            admin.PatchAsJsonAsync($"{Jobs}/{IdOf(job)}/rows/{IdOf(invalid)}", new { values = new { hsnCode = "7310" }, version = VersionOf(invalid) }),
            HttpStatusCode.OK);
        await ExpectAsync(admin.PostAsync($"{Jobs}/{IdOf(job)}/revalidate", null), HttpStatusCode.Accepted);
        job = await JobAsync(admin, IdOf(job));
        Assert.Equal((2, 2, 0), Counts(job));
        Assert.Equal((2, 0, 0), Results(await ImportAsync(admin, job)));
    }

    /// <summary>A staff reduction above the approval value waits; the approval posts it, the batch expiring first being used first.</summary>
    private async Task ReduceWithApprovalAsync(HttpClient admin, Guid itemId)
    {
        var version = VersionOf(await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK));
        await ExpectAsync(admin.PatchAsJsonAsync(Settings, new { version, approvalValue = 1000 }), HttpStatusCode.OK);
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        var waiting = await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 30, reason: "Damaged in store"), HttpStatusCode.Accepted);
        Assert.Equal(("pending-approval", 1500m), (Str(waiting, "status"), waiting.GetProperty("value").GetDecimal()));
        Assert.Equal(80m, await OnHandAsync(admin, itemId));

        var request = Assert.Single(await ItemsAsync(admin, $"{Approvals}?status=pending"));
        await ExpectAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), HttpStatusCode.OK);

        Assert.Equal(50m, await OnHandAsync(admin, itemId));
        Assert.Equal([10m, 40m], await HoldingsAsync(admin, itemId));
        var movements = await ItemsAsync(admin, ItemPath(itemId) + "/movements");
        Assert.Contains(movements, m => Str(m, "source") == "adjustment" && m.GetProperty("quantity").GetDecimal() == -30m);
        await AssertLedgerAsync(itemId);
    }

    /// <summary>Stock-ins at 50 and 60: the latest price and the average by quantity.</summary>
    private async Task StockRawMaterialAsync(HttpClient admin, Guid kg)
    {
        var material = await CreateAsync(admin, "/v1/raw-materials", new { code = "RM-FLOUR", name = "Sample Flour", unitId = kg });
        var itemId = material.GetProperty("stockItemId").GetGuid();
        await ExpectAsync(PostAsync(admin, Receipts, new { stockItemId = itemId, lines = new[] { new { quantity = 10m, unitCost = 50m } } }), HttpStatusCode.Created);
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddMinutes(1);
        await ExpectAsync(PostAsync(admin, Receipts, new { stockItemId = itemId, lines = new[] { new { quantity = 30m, unitCost = 60m } } }), HttpStatusCode.Created);

        var history = await ExpectAsync(admin.GetAsync($"/v1/raw-materials/{IdOf(material)}/price-history"), HttpStatusCode.OK);
        Assert.Equal((60m, 57.5m), (history.GetProperty("latestPrice").GetDecimal(), history.GetProperty("averagePrice").GetDecimal()));
    }

    private static async Task MisprintLabelsAsync(HttpClient admin, Guid productId, Guid pcs)
    {
        var label = await CreateAsync(admin, "/v1/labels", new { name = "Front label", productId, size = "200 g", language = "English", unitId = pcs });
        var itemId = label.GetProperty("stockItemId").GetGuid();
        await ExpectAsync(PostAsync(admin, Receipts, new { stockItemId = itemId, lines = new[] { new { quantity = 100m, unitCost = 1m } } }), HttpStatusCode.Created);
        await ExpectAsync(PostAsync(admin, "/v1/stock/wastage", new { stockItemId = itemId, reason = "misprint", quantity = 20m }), HttpStatusCode.Created);
        Assert.Equal(80m, await OnHandAsync(admin, itemId));
    }

    private async Task RaiseAlertsAsync(HttpClient admin, Guid itemId)
    {
        var item = await ItemAsync(admin, itemId);
        await ExpectAsync(
            admin.PutAsJsonAsync($"{ItemPath(itemId)}/thresholds", new { minStockQty = 100, reorderQty = 100, version = VersionOf(item) }), HttpStatusCode.OK);

        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(StockAlertJob.JobName, CancellationToken.None));

        var alerts = await ItemsAsync(admin, "/v1/alerts");
        Assert.Equal(("low-stock", 50m), Assert.Single(alerts.Where(a => Str(a, "kind") == "low-stock").Select(a => (Str(a, "kind"), a.GetProperty("onHandQty").GetDecimal()))));
        var expiring = alerts.Where(a => Str(a, "kind") == "expiry").OrderBy(a => Str(a, "expiryDate"), StringComparer.Ordinal);
        Assert.Equal([(15, Today(10)), (30, Today(20))], expiring.Select(a => (a.GetProperty("thresholdDays").GetInt32(), Str(a, "expiryDate")!)));
        Assert.Contains(await ItemsAsync(admin, "/v1/notifications"), n => Str(n, "type") == "stock-alerts");
    }

    /// <summary>50 biscuits at 50 (selling 95), 40 kg flour at 50 and 60, 80 labels at 1.</summary>
    private static async Task ValueStockAsync(HttpClient admin)
    {
        var value = await ExpectAsync(admin.GetAsync("/v1/stock/valuation"), HttpStatusCode.OK);
        Assert.Equal((4880m, 4750m), (value.GetProperty("totalAtCost").GetDecimal(), value.GetProperty("totalAtSelling").GetDecimal()));
    }

    private static async Task PrintLabelsAsync(HttpClient admin, Guid productId)
    {
        using var response = await admin.PostAsJsonAsync("/v1/barcode-labels/pdf", new { items = new[] { new { productId, count = 10 } } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(10, pdf.GetPages().Sum(p => p.GetImages().Count()));
    }

    private static async Task<List<decimal>> HoldingsAsync(HttpClient admin, Guid itemId) =>
        [.. (await ItemAsync(admin, itemId)).GetProperty("holdings").EnumerateArray().Select(h => h.GetProperty("quantity").GetDecimal())];

    /// <summary>A date so many days after the fake clock's today (10:00 UTC is the same date in India).</summary>
    private string Today(int plusDays) => DateOnly.FromDateTime(Factory.Clock.UtcNow.UtcDateTime).AddDays(plusDays).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static byte[] DemoFile(string entity)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllBytes(Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Kalgee.sln not found."), "docs", "demo", "data", "PH-1", entity + ".csv"));
    }

    /// <summary>The first line of a CSV file without a byte order mark.</summary>
    private static string FirstLine(byte[] csv) => System.Text.Encoding.UTF8.GetString(csv).TrimStart('﻿').Split('\n')[0].Trim();
}
