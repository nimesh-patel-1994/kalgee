using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Alerts;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Purchase orders, their approval, numbers and the draft from an alert (TS-025). Test data only.</summary>
[Trait("Batch", "WB-2.1.1")]
public sealed class PurchaseOrderTests : StockTestBase
{
    private const string Orders = "/v1/purchase-orders";

    public PurchaseOrderTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-168")]
    public async Task AboveThePoApprovalValue_StaffWaitsForTheCompanyAdmin_WhoDecidesOnce()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/settings", new { version = 0, poApprovalValue = 50000 }), HttpStatusCode.OK);
        var staff = await StaffWithAsync("purchase_orders:view", "purchase_orders:create", "purchase_orders:edit");

        // Above the value: pending, one request, the Company Admin is told.
        var big = await DraftAsync(staff, supplier, item, 60000);
        var key = Guid.NewGuid();
        var url = $"{Orders}/{IdOf(big)}/submit";
        var waiting = await ExpectAsync(SendWithKeyAsync(staff, url, new { version = VersionOf(big) }, key), HttpStatusCode.Accepted);
        var replay = await ExpectAsync(SendWithKeyAsync(staff, url, new { version = VersionOf(big) }, key), HttpStatusCode.Accepted);
        Assert.True(JsonElement.DeepEquals(waiting, replay), $"Replay differs: {replay}");
        Assert.Equal(("draft", "pending"), (Str(waiting, "status"), Str(waiting, "approval")));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from approval_requests where entity_id = '{IdOf(big)}' and request_type = 'purchase-order' and amount = 60000"));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from notifications where user_id = '{AshaId}' and type = 'approval-requested' and link = '/purchasing/orders/{IdOf(big)}'"));
        var inbox = await ExpectAsync(admin.GetAsync(Approvals), HttpStatusCode.OK);
        Assert.Equal((0, 0), (inbox.GetProperty("pendingCount").GetInt32(), inbox.GetProperty("items").GetArrayLength()));
        Assert.Equal(IdOf(big), IdOf(Assert.Single(await ItemsAsync(admin, $"{Orders}?approval=pending"))));

        // At the value: approved at once; so is the Company Admin's own order above it.
        var atValue = await SubmitAsync(staff, await DraftAsync(staff, supplier, item, 50000), HttpStatusCode.OK);
        Assert.Equal(("approved", "none"), (Str(atValue, "status"), Str(atValue, "approval")));
        var own = await SubmitAsync(admin, await DraftAsync(admin, supplier, item, 60000), HttpStatusCode.OK);
        Assert.Equal("approved", Str(own, "status"));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from approval_requests where request_type = 'purchase-order'"));

        // Staff cannot decide; the Company Admin does, once.
        var approve = $"{Orders}/{IdOf(big)}/approve";
        using (var refused = await PostAsync(staff, approve, new { version = VersionOf(waiting) }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        var approved = await ExpectAsync(PostAsync(admin, approve, new { version = VersionOf(waiting) }), HttpStatusCode.OK);
        Assert.Equal(("approved", "none"), (Str(approved, "status"), Str(approved, "approval")));
        await ExpectProblemAsync(PostAsync(admin, approve, new { version = VersionOf(waiting) }), 409, "approval-already-decided");
        Assert.Equal("1", await ScalarAsync("select count(*)::text from notifications where type = 'approval-decided'"));

        // Rejected with a note: an editable draft again, which can be submitted again.
        var second = await SubmitAsync(staff, await DraftAsync(staff, supplier, item, 70000), HttpStatusCode.Accepted);
        var rejected = await ExpectAsync(PostAsync(admin, $"{Orders}/{IdOf(second)}/reject", new { version = VersionOf(second), note = "Too much for now" }), HttpStatusCode.OK);
        Assert.Equal(("draft", "rejected", "Too much for now"), (Str(rejected, "status"), Str(rejected, "approval"), Str(rejected, "rejectionNote")));
        var edited = await ExpectAsync(staff.PutAsJsonAsync($"{Orders}/{IdOf(second)}", Update(supplier, item, 1, 55000, VersionOf(rejected))), HttpStatusCode.OK);
        var again = await SubmitAsync(staff, edited, HttpStatusCode.Accepted);
        Assert.Equal("pending", Str(again, "approval"));

        // Without a PO value the stock approval value (5,000) applies.
        var settings = await ExpectAsync(admin.GetAsync("/v1/company/settings"), HttpStatusCode.OK);
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/settings", new { version = VersionOf(settings), poApprovalValue = (decimal?)null }), HttpStatusCode.OK);
        await SubmitAsync(staff, await DraftAsync(staff, supplier, item, 5001), HttpStatusCode.Accepted);
    }

    [Fact]
    [Trait("Scenario", "BE-T-169")]
    public async Task Commands_ValidateTheirInput_AndKeepTheStatusRules()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        var body = Body(supplier, item, 2, 100);
        var key = Guid.NewGuid();

        var first = await ExpectAsync(SendWithKeyAsync(admin, Orders, body, key), HttpStatusCode.Created);
        var second = await ExpectAsync(SendWithKeyAsync(admin, Orders, body, key), HttpStatusCode.Created);
        Assert.Equal(IdOf(first), IdOf(second));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from purchase_orders"));
        Assert.Equal((200m, 2m), (first.GetProperty("grandTotal").GetDecimal(), first.GetProperty("lines")[0].GetProperty("openQty").GetDecimal()));

        await ExpectInvalidAsync(PostAsync(admin, Orders, new { supplierId = supplier, orderDate = "2026-11-15", expectedDate = "2026-11-14", lines = Lines(item, 1, 1) }), "expectedDate");
        var line = new { stockItemId = item, quantity = 1, rate = 1, igstRate = 0 };
        await ExpectProblemAsync(PostAsync(admin, Orders, new { supplierId = supplier, lines = new[] { line, line } }), 400, "duplicate-item");
        await ExpectProblemAsync(PostAsync(admin, Orders, new { supplierId = supplier, lines = new[] { new { stockItemId = item, quantity = 1, rate = 1, igstRate = 7 } } }), 422, "rate-not-in-tax-master");
        var inactive = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Closed Traders", stateCode = "24" }));
        await Factory.ExecuteAsOwnerAsync($"update suppliers set active = false where id = '{inactive}'");
        await ExpectProblemAsync(PostAsync(admin, Orders, Body(inactive, item, 1, 1)), 422, "supplier-inactive");

        // Stale version; then not editable while pending.
        var staff = await StaffWithAsync("purchase_orders:view", "purchase_orders:edit");
        var path = $"{Orders}/{IdOf(first)}";
        var updated = await ExpectAsync(admin.PutAsJsonAsync(path, Update(supplier, item, 1, 9000, VersionOf(first))), HttpStatusCode.OK);
        using (var stale = await admin.PutAsJsonAsync(path, Update(supplier, item, 1, 1, VersionOf(first))))
        {
            await AssertProblemAsync(stale, 409, "conflict-version");
        }

        var pending = await SubmitAsync(staff, updated, HttpStatusCode.Accepted);
        using (var locked = await admin.PutAsJsonAsync(path, Update(supplier, item, 1, 1, VersionOf(pending))))
        {
            await AssertProblemAsync(locked, 422, "po-not-editable");
        }

        await ExpectProblemAsync(PostAsync(admin, $"{path}/cancel", new { version = VersionOf(pending) }), 422, "po-not-cancellable");

        var draft = await DraftAsync(admin, supplier, item, 10);
        var cancelled = await ExpectAsync(PostAsync(admin, $"{Orders}/{IdOf(draft)}/cancel", new { version = VersionOf(draft) }), HttpStatusCode.OK);
        Assert.Equal("cancelled", Str(cancelled, "status"));
        var approved = await SubmitAsync(admin, await DraftAsync(admin, supplier, item, 10), HttpStatusCode.OK);
        var closed = await ExpectAsync(PostAsync(admin, $"{Orders}/{IdOf(approved)}/cancel", new { version = VersionOf(approved) }), HttpStatusCode.OK);
        Assert.Equal("cancelled", Str(closed, "status"));
        Assert.Equal(2, (await ItemsAsync(admin, $"{Orders}?status=cancelled&supplierId={supplier}&sort=expectedDate&q=po/")).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-170")]
    public async Task ALowStockAlert_BecomesOneDraftPurchaseOrder()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, _) = await SupplierAndMaterialAsync(admin, "RM-0");
        var unit = await UnitIdAsync(admin, 3);
        var material = await CreateAsync(admin, "/v1/raw-materials", new { code = "RM-LOW", name = "Low material", unitId = unit, defaultSupplierId = supplier });
        var materialItem = material.GetProperty("stockItemId").GetGuid();
        var packingItem = (await CreateAsync(admin, "/v1/packing-items", new { name = "Sample box", kind = "box", unitId = unit })).GetProperty("stockItemId").GetGuid();
        var resolvedItem = await RawMaterialAsync(admin, "RM-RES");
        await OpenAsync(admin, materialItem, new { quantity = 1, unitCost = 12.5m });
        await Factory.ExecuteAsOwnerAsync($"update stock_items set min_stock_qty = 10, reorder_qty = 25 where id in ('{materialItem}', '{packingItem}', '{resolvedItem}')");
        var other = await AsAsync(ChitraId);
        var otherItem = await RawMaterialAsync(other, "RM-B");
        await Factory.ExecuteAsOwnerAsync($"update stock_items set min_stock_qty = 10 where id = '{otherItem}'");
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(StockAlertJob.JobName, CancellationToken.None));

        var alert = await AlertOfAsync(materialItem);
        var url = $"/v1/alerts/{alert}/purchase-order";
        using var none = new HttpRequestMessage(HttpMethod.Post, url);
        var draft = await ExpectAsync(admin.SendAsync(none), HttpStatusCode.Created);
        var line = draft.GetProperty("lines")[0];
        Assert.Equal(
            ("draft", supplier, materialItem, 25m, 12.5m),
            (Str(draft, "status"), draft.GetProperty("supplierId").GetGuid(), line.GetProperty("stockItemId").GetGuid(), line.GetProperty("quantity").GetDecimal(), line.GetProperty("rate").GetDecimal()));
        Assert.Equal(IdOf(draft), IdOf(await ExpectAsync(PostAsync(admin, url, new { }), HttpStatusCode.OK)));

        var packingUrl = $"/v1/alerts/{await AlertOfAsync(packingItem)}/purchase-order";
        await ExpectProblemAsync(PostAsync(admin, packingUrl, new { }), 422, "supplier-required");
        await ExpectAsync(PostAsync(admin, packingUrl, new { supplierId = supplier }), HttpStatusCode.Created);

        var resolved = await AlertOfAsync(resolvedItem);
        await Factory.ExecuteAsOwnerAsync($"update alerts set resolved_at = now() where id = '{resolved}'");
        await ExpectProblemAsync(PostAsync(admin, $"/v1/alerts/{resolved}/purchase-order", new { supplierId = supplier }), 422, "alert-not-open");
        await ExpectProblemAsync(PostAsync(admin, $"/v1/alerts/{await AlertOfAsync(otherItem)}/purchase-order", new { }), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-171")]
    public async Task AnotherCompanyFindsNothing_AndStaffNeedThePermission()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);
        var order = await DraftAsync(admin, supplier, item, 100);
        var other = await AsAsync(ChitraId);
        var (otherSupplier, otherItem) = await SupplierAndMaterialAsync(other, "RM-B");
        var path = $"{Orders}/{IdOf(order)}";
        var version = new { version = VersionOf(order), note = "Not ours" };

        await ExpectProblemAsync(other.GetAsync(path), 404, "not-found");
        await ExpectProblemAsync(other.PutAsJsonAsync(path, Update(otherSupplier, otherItem, 1, 1, VersionOf(order))), 404, "not-found");
        foreach (var action in new[] { "submit", "approve", "reject", "cancel" })
        {
            await ExpectProblemAsync(PostAsync(other, $"{path}/{action}", version), 404, "not-found");
        }

        Assert.Empty(await ItemsAsync(other, Orders));
        await ExpectProblemAsync(PostAsync(admin, Orders, Body(otherSupplier, item, 1, 1)), 404, "not-found");
        await ExpectProblemAsync(PostAsync(admin, Orders, Body(supplier, otherItem, 1, 1)), 404, "not-found");
        var staff = await StaffWithAsync("purchase_orders:view");
        using var refused = await PostAsync(staff, Orders, Body(supplier, item, 1, 1));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-172")]
    public async Task Numbers_AreOneSeriesPerFinancialYear_WithoutDuplicatesOrUseByARollback()
    {
        var admin = await AsAsync(AshaId);
        var (supplier, item) = await SupplierAndMaterialAsync(admin);

        var orders = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => DraftAsync(admin, supplier, item, 10)));
        Assert.Equal(
            Enumerable.Range(1, 20).Select(n => $"PO/2627/{n:00000}"),
            orders.Select(o => Str(o, "number")!).Order(StringComparer.Ordinal));

        // A create that is rolled back after it took a number gives the number back.
        await Factory.ExecuteAsOwnerAsync(
            """
            create function test_refuse_line() returns trigger language plpgsql as $$ begin raise exception 'test fault'; end $$;
            create trigger trg_test_refuse_line before insert on purchase_order_lines for each row execute function test_refuse_line();
            """);
        using (var failed = await PostAsync(admin, Orders, Body(supplier, item, 1, 10)))
        {
            Assert.False(failed.IsSuccessStatusCode);
        }

        await Factory.ExecuteAsOwnerAsync("drop trigger trg_test_refuse_line on purchase_order_lines; drop function test_refuse_line();");
        Assert.Equal("PO/2627/00021", Str(await DraftAsync(admin, supplier, item, 10), "number"));

        var nextYear = await ExpectAsync(PostAsync(admin, Orders, new { supplierId = supplier, orderDate = "2027-04-01", lines = Lines(item, 1, 10) }), HttpStatusCode.Created);
        Assert.Equal("PO/2728/00001", Str(nextYear, "number"));
    }

    private async Task<Guid> AlertOfAsync(Guid stockItemId) =>
        Guid.Parse(await ScalarAsync($"select id::text from alerts where stock_item_id = '{stockItemId}' and kind = 'low-stock'"));

    private static async Task<(Guid Supplier, Guid Item)> SupplierAndMaterialAsync(HttpClient admin, string code = "RM-1")
    {
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills " + code, stateCode = "24" }));
        return (supplier, await RawMaterialAsync(admin, code));
    }

    private static object[] Lines(Guid item, decimal quantity, decimal rate) => [new { stockItemId = item, quantity, rate, igstRate = 0 }];

    private static object Body(Guid supplier, Guid item, decimal quantity, decimal rate) => new { supplierId = supplier, lines = Lines(item, quantity, rate) };

    private static object Update(Guid supplier, Guid item, decimal quantity, decimal rate, long version) =>
        new { supplierId = supplier, lines = Lines(item, quantity, rate), version };

    private static Task<JsonElement> DraftAsync(HttpClient client, Guid supplier, Guid item, decimal total) =>
        ExpectAsync(PostAsync(client, Orders, Body(supplier, item, 1, total)), HttpStatusCode.Created);

    private static Task<JsonElement> SubmitAsync(HttpClient client, JsonElement order, HttpStatusCode expected) =>
        ExpectAsync(SendWithKeyAsync(client, $"{Orders}/{IdOf(order)}/submit", new { version = VersionOf(order) }, Guid.NewGuid()), expected);
}
