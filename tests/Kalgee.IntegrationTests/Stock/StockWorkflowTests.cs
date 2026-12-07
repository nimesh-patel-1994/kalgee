using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Stock;

/// <summary>Opening stock, adjustments, approvals and the stock queries over the API (TS-017 MS-1.4 steps 4 to 7, BE-053 to BE-055).</summary>
[Trait("Batch", "WB-1.4.2")]
public sealed class StockWorkflowTests : StockTestBase
{
    public StockWorkflowTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-112")]
    public async Task OpeningStock_IsOneLotInTheLedger_AndTheSameKeyPostsOnce()
    {
        var admin = await AsAsync(AshaId);
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills", stateCode = "24" }));
        var itemId = await RawMaterialAsync(admin, CompanyA);
        var body = new
        {
            stockItemId = itemId,
            lines = new[] { new { number = "LOT-0001", quantity = 50m, unitCost = 12.5m, expiryDate = "2027-06-30", supplierId = supplier } },
        };
        var key = Guid.NewGuid();

        var first = await ExpectAsync(SendWithKeyAsync(admin, Opening, body, key), HttpStatusCode.Created);
        var again = await ExpectAsync(SendWithKeyAsync(admin, Opening, body, key), HttpStatusCode.Created);

        Assert.True(JsonElement.DeepEquals(first, again), $"Replay differs: {again}");
        Assert.Equal(50m, first.GetProperty("onHandQty").GetDecimal());
        var movement = Assert.Single(first.GetProperty("movements").EnumerateArray());
        Assert.Equal(("opening", 50m, 50m, "LOT-0001"), (Str(movement, "source"), movement.GetProperty("quantity").GetDecimal(), movement.GetProperty("balanceAfter").GetDecimal(), Str(movement, "holdingNumber")));
        Assert.Equal("1|50.000|50.000|12.5000|2027-06-30|" + supplier, await ScalarAsync(
            $"select count(*) over ()::text || '|' || qty_received::text || '|' || qty_on_hand::text || '|' || unit_cost::text || '|' || expiry_date::text || '|' || supplier_id::text from inventory_lots where stock_item_id = '{itemId}'"));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from stock_movements where stock_item_id = '{itemId}' and movement_source = 'opening' and qty_delta = 50"));

        var lot = Assert.Single((await ItemAsync(admin, itemId)).GetProperty("holdings").EnumerateArray());
        Assert.Equal(("lot", "Sample Mills", 50m), (Str(lot, "kind"), Str(lot, "supplierName"), lot.GetProperty("quantity").GetDecimal()));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-113")]
    public async Task AnAdjustmentAboveTheValue_WaitsForApproval_NeedsAReason_AndFailsWhenStockIsGone()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(100, unitCost: 200));
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        // Without a reason.
        await ExpectInvalidAsync(AdjustAsync(staff, itemId, "reduce", 1, reason: " "), "reason");

        // 60 × 200 = 12,000 above the default 5,000: stock changes only after approval (AC WB-1.4.2 #3).
        var waiting = await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        Assert.Equal(("pending-approval", 12000m), (Str(waiting, "status"), waiting.GetProperty("value").GetDecimal()));
        Assert.Equal(100m, await OnHandAsync(admin, itemId));

        // Meanwhile the admin takes 50: the approval finds 50 left and fails, and that is kept.
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 50), HttpStatusCode.Created);
        var request = await PendingAsync(admin);
        var approveKey = Guid.NewGuid();
        var decision = new { version = VersionOf(request), note = "Checked on the shelf" };
        using var approve = await SendWithKeyAsync(admin, $"{Approvals}/{IdOf(request)}/approve", decision, approveKey);
        await AssertProblemAsync(approve, 422, "insufficient-stock");

        // The same key replays the 422 (stored with the failed state), not 409 approval-already-decided.
        using var retried = await SendWithKeyAsync(admin, $"{Approvals}/{IdOf(request)}/approve", decision, approveKey);
        await AssertProblemAsync(retried, 422, "insufficient-stock");
        var replayed = await ReadJsonAsync(retried);
        Assert.Equal(50m, replayed.GetProperty("available").GetDecimal());
        Assert.True(JsonElement.DeepEquals(await ReadJsonAsync(approve), replayed), $"The replay is not the stored 422: {replayed}");

        // The approver's note stays the note; the reason is the adjustment's.
        var failed = Assert.Single(await ItemsAsync(admin, $"{Approvals}?status=failed"));
        Assert.Equal(("failed", "failed", "Checked on the shelf"), (Str(failed, "status"), Str(failed.GetProperty("adjustment"), "status"), Str(failed, "note")));
        Assert.Contains("50", Str(failed.GetProperty("adjustment"), "failureReason"), StringComparison.Ordinal);
        Assert.Equal(50m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);

        // An approved one posts.
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 40, reason: "Damaged in store"), HttpStatusCode.Accepted);
        Assert.Equal(50m, await OnHandAsync(admin, itemId));
        var next = await PendingAsync(admin);
        var approved = await ExpectAsync(PostAsync(admin, $"{Approvals}/{IdOf(next)}/approve", new { version = VersionOf(next) }), HttpStatusCode.OK);
        Assert.Equal(("approved", "applied"), (Str(approved, "status"), Str(approved.GetProperty("adjustment"), "status")));
        Assert.Equal(10m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-113")]
    public async Task AnAdditionThatCanNoLongerBePosted_FailsAtApproval_InsteadOfStayingPending()
    {
        var admin = await AsAsync(AshaId);
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills", stateCode = "24" }));
        var itemId = await RawMaterialAsync(admin, CompanyA);
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        // 100 × 60 = 6,000 above the default 5,000: both wait.
        await ExpectAsync(AdjustAsync(staff, itemId, "add", 100, newHolding: new { number = "LOT-GONE", quantity = 100, unitCost = 60, supplierId = supplier }), HttpStatusCode.Accepted);
        await ExpectAsync(AdjustAsync(staff, itemId, "add", 100, newHolding: new { number = "LOT-TAKEN", quantity = 100, unitCost = 60 }), HttpStatusCode.Accepted);
        var requests = await ItemsAsync(admin, $"{Approvals}?status=pending");
        Assert.Equal(2, requests.Count);

        // The supplier is deactivated and the other number is used by opening stock before the approvals.
        await Factory.ExecuteAsOwnerAsync($"update suppliers set active = false where id = '{supplier}'");
        await OpenAsync(admin, itemId, new { number = "LOT-TAKEN", quantity = 1, unitCost = 1 });

        foreach (var request in requests)
        {
            await ExpectProblemAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), 422, "approval-failed");
        }

        var failed = await ItemsAsync(admin, $"{Approvals}?status=failed");
        Assert.Equal(2, failed.Count);
        Assert.All(failed, f => Assert.False(string.IsNullOrEmpty(Str(f.GetProperty("adjustment"), "failureReason"))));
        Assert.Equal((0, 1m), ((await ExpectAsync(admin.GetAsync(Approvals), HttpStatusCode.OK)).GetProperty("pendingCount").GetInt32(), await OnHandAsync(admin, itemId)));
        await AssertLedgerAsync(itemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-157")]
    public async Task Approvals_AreDecidedOnce_ByTheCompanyAdmin()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(200, unitCost: 100));
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        // Staff above the value waits; the Company Admin above the value is applied at once.
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var direct = await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 60), HttpStatusCode.Created);
        Assert.Equal("applied", Str(direct, "status"));
        Assert.Equal(140m, await OnHandAsync(admin, itemId));
        var inbox = await ExpectAsync(admin.GetAsync(Approvals), HttpStatusCode.OK);
        Assert.Equal(1, inbox.GetProperty("pendingCount").GetInt32());

        // Staff may not decide.
        var request = await PendingAsync(admin);
        await ExpectProblemAsync(PostAsync(staff, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), 403, "forbidden");
        await ExpectProblemAsync(staff.GetAsync(Approvals), 403, "forbidden");

        // Approve; the same key again replays; another key is told it is decided.
        var key = Guid.NewGuid();
        var approved = await ExpectAsync(SendWithKeyAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }, key), HttpStatusCode.OK);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }, key), HttpStatusCode.OK);
        Assert.True(JsonElement.DeepEquals(approved, replay), $"Replay differs: {replay}");
        Assert.Equal(("approved", "Asha Admin"), (Str(approved, "status"), Str(approved, "decidedByName")));
        await ExpectProblemAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(approved) }), 409, "approval-already-decided");
        Assert.Equal(80m, await OnHandAsync(admin, itemId));

        // Reject needs a note.
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var toReject = await PendingAsync(admin);
        await ExpectInvalidAsync(admin.PostAsJsonAsync($"{Approvals}/{IdOf(toReject)}/reject", new { version = VersionOf(toReject) }), "note");
        var rejected = await ExpectAsync(admin.PostAsJsonAsync($"{Approvals}/{IdOf(toReject)}/reject", new { version = VersionOf(toReject), note = "Count again first" }), HttpStatusCode.OK);
        Assert.Equal(("rejected", "rejected", "Count again first"), (Str(rejected, "status"), Str(rejected.GetProperty("adjustment"), "status"), Str(rejected, "note")));
        Assert.Equal(80m, await OnHandAsync(admin, itemId));

        // The Super Admin through 'login as' may approve, and the decision is audited as such (SEC-BE-020).
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var viaSupport = await PendingAsync(admin);
        var acting = await AsImpersonatingAsync(SuperAdminId, CompanyA);
        var supported = await ExpectAsync(PostAsync(acting, $"{Approvals}/{IdOf(viaSupport)}/approve", new { version = VersionOf(viaSupport) }), HttpStatusCode.OK);
        Assert.True(supported.GetProperty("viaImpersonation").GetBoolean());
        var audit = Assert.Single(await AuditRowsAsync(), a => a.EntityId == IdOf(viaSupport) && a.Action == "update");
        Assert.Equal((SuperAdminId, true, CompanyA), (audit.ActorUserId!.Value, audit.ViaImpersonation, audit.CompanyId!.Value));
        Assert.Equal(20m, await OnHandAsync(admin, itemId));
        await AssertLedgerAsync(itemId);

        var all = await ExpectAsync(admin.GetAsync($"{Approvals}?status=all"), HttpStatusCode.OK);
        Assert.Equal((3, 0), (all.GetProperty("items").GetArrayLength(), all.GetProperty("pendingCount").GetInt32()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-114")]
    public async Task TheQueries_ShowBatchesInFefoOrder_AndThePreviewMatchesTheAllocator()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(4, unitCost: 20, expiry: "2027-01-20", number: "LATE"), Batch(3, unitCost: 10, expiry: "2027-01-10", number: "EARLY"));

        var detail = await ItemAsync(admin, itemId);
        var batches = detail.GetProperty("holdings").EnumerateArray().ToList();
        Assert.Equal(["EARLY", "LATE"], batches.Select(b => Str(b, "number")));
        Assert.Equal([3m, 4m], batches.Select(b => b.GetProperty("quantity").GetDecimal()));
        Assert.Equal([95m, 95m], batches.Select(b => b.GetProperty("sellingPrice").GetDecimal()));
        Assert.Equal((7m, 2, "2027-01-10"), (detail.GetProperty("onHandQty").GetDecimal(), detail.GetProperty("holdingCount").GetInt32(), Str(detail, "nearestExpiry")));

        var preview = await ExpectAsync(admin.GetAsync($"{ItemPath(itemId)}/allocation-preview?quantity=5"), HttpStatusCode.OK);
        Assert.True(preview.GetProperty("sufficient").GetBoolean());
        Assert.Equal([("EARLY", 3m), ("LATE", 2m)], preview.GetProperty("lines").EnumerateArray().Select(l => (Str(l, "number")!, l.GetProperty("quantity").GetDecimal())));
        Assert.Equal(70m, preview.GetProperty("value").GetDecimal());
        var pinned = await ExpectAsync(admin.GetAsync($"{ItemPath(itemId)}/allocation-preview?quantity=5&holdingId={IdOf(batches[1])}"), HttpStatusCode.OK);
        Assert.Equal((false, 4m), (pinned.GetProperty("sufficient").GetBoolean(), pinned.GetProperty("available").GetDecimal()));
        Assert.Empty(pinned.GetProperty("lines").EnumerateArray());

        // The ledger, the list and an empty batch.
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 3), HttpStatusCode.Created);
        var movements = await ItemsAsync(admin, $"{ItemPath(itemId)}/movements");
        Assert.Equal(["adjustment", "opening", "opening"], movements.Select(m => Str(m, "source")));
        Assert.Equal(-3m, movements[0].GetProperty("quantity").GetDecimal());
        Assert.Single(await ItemsAsync(admin, $"{ItemPath(itemId)}/movements?source=adjustment"));
        Assert.Single((await ItemAsync(admin, itemId)).GetProperty("holdings").EnumerateArray());
        Assert.Equal(2, (await ItemAsync(admin, itemId, includeEmpty: true)).GetProperty("holdings").GetArrayLength());

        var list = await ItemsAsync(admin, "/v1/stock/items?itemType=finished-good");
        var row = Assert.Single(list);
        Assert.Equal((itemId, 4m, "Item SKU-1"), (IdOf(row), row.GetProperty("onHandQty").GetDecimal(), Str(row, "name")));
        await ExpectInvalidAsync(admin.GetAsync("/v1/stock/items"), "itemType");
        var adjustments = await ItemsAsync(admin, $"{Adjustments}?stockItemId={itemId}");
        Assert.Equal(("applied", "Asha Admin"), (Str(adjustments[0], "status"), Str(adjustments[0], "requestedByName")));
    }

    private static async Task<JsonElement> PendingAsync(HttpClient admin) =>
        Assert.Single(await ItemsAsync(admin, $"{Approvals}?status=pending"));
}
