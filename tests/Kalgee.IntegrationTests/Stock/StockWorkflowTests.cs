using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Domain.Notifications;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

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
    [Trait("Scenario", "BE-T-157")]
    public async Task ApprovalNotifications_ReachTheCompanyAdminsOnce_AndTellTheRequesterTheOutcome()
    {
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(200, unitCost: 100));
        var staffId = await AddStaffAsync(CompanyA, "Sita Staff", await AddRoleAsync(CompanyA, "Stock keeper", "stock:view", "stock:edit"));
        var staff = await AsAsync(staffId);
        var staffEmail = (await UserRowAsync(staffId)).Email!;

        // Without preference rows both new types are listed: approval-requested by email, approval-decided not.
        var defaults = await ExpectAsync(staff.GetAsync(NotificationPreferences), HttpStatusCode.OK);
        Assert.Equal(
            [("approval-requested", true), ("approval-decided", false)],
            defaults.GetProperty("preferences").EnumerateArray().Select(p => (Str(p, "type")!, p.GetProperty("email").GetBoolean())).Where(p => p.Item1.StartsWith("approval-", StringComparison.Ordinal)));

        // Staff above the value: to the Company Admin of company A (in-app and email by default), not to the admin of company B.
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var request = await PendingAsync(admin);
        var requested = Assert.Single(await NotificationsAsync($"approval:{IdOf(request)}:requested"));
        Assert.Equal(
            (AshaId, NotificationType.ApprovalRequested, CompanyA, "Stock adjustment waiting for approval", "/approvals", "Sita Staff asks to reduce 60 u0 of Item SKU-1 (value ₹6,000.00)."),
            (requested.UserId, requested.Type, requested.CompanyId, requested.Title, requested.Link, requested.Body));
        var adminMail = Assert.Single(Factory.Emails.Sent, m => m.Subject == "Stock adjustment waiting for approval");
        Assert.Equal((EmailA, requested.Body), (adminMail.To, adminMail.Text));
        Assert.DoesNotContain(await NotificationsAsync("approval:"), n => n.UserId == ChitraId);

        // The Company Admin's own adjustment above the value posts at once and notifies nobody.
        var count = (await NotificationsAsync("approval:")).Count;
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 60), HttpStatusCode.Created);
        Assert.Equal(count, (await NotificationsAsync("approval:")).Count);

        // Approve, the replay and the 409: the requester gets approval-decided once, in-app only (email off by default).
        var key = Guid.NewGuid();
        var approveUrl = $"{Approvals}/{IdOf(request)}/approve";
        var approved = await ExpectAsync(SendWithKeyAsync(admin, approveUrl, new { version = VersionOf(request) }, key), HttpStatusCode.OK);
        await ExpectAsync(SendWithKeyAsync(admin, approveUrl, new { version = VersionOf(request) }, key), HttpStatusCode.OK);
        await ExpectProblemAsync(PostAsync(admin, approveUrl, new { version = VersionOf(approved) }), 409, "approval-already-decided");
        var decided = Assert.Single(await NotificationsAsync($"approval:{IdOf(request)}:decided"));
        Assert.Equal(
            (staffId, NotificationType.ApprovalDecided, "Stock adjustment approved", "/stock/adjustments?status=applied"),
            (decided.UserId, decided.Type, decided.Title, decided.Link));
        Assert.Equal("Your request to reduce 60 u0 of Item SKU-1 (value ₹6,000.00) was approved.", decided.Body);
        Assert.Single(await NotificationsAsync($"approval:{IdOf(request)}:requested"));
        Assert.Empty(MailsTo(staffEmail));

        // The requester switches the email on: a rejection carries the note, in-app and by email.
        await ExpectAsync(staff.PutAsJsonAsync(NotificationPreferences, new { preferences = new[] { new { type = "approval-decided", email = true } } }), HttpStatusCode.OK);
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var toReject = await PendingAsync(admin);
        await ExpectAsync(admin.PostAsJsonAsync($"{Approvals}/{IdOf(toReject)}/reject", new { version = VersionOf(toReject), note = "Count again first" }), HttpStatusCode.OK);
        var rejected = Assert.Single(await NotificationsAsync($"approval:{IdOf(toReject)}:decided"));
        Assert.Equal(("Stock adjustment rejected", "/stock/adjustments?status=rejected"), (rejected.Title, rejected.Link));
        Assert.EndsWith(" Note: Count again first", rejected.Body, StringComparison.Ordinal);
        var mail = Assert.Single(MailsTo(staffEmail));
        Assert.Equal((rejected.Title, rejected.Body), (mail.Subject, mail.Text));

        // The stock is gone before the approval: failed and committed, and the requester is told why.
        await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        var toFail = await PendingAsync(admin);
        await ExpectAsync(AdjustAsync(admin, itemId, "reduce", 50), HttpStatusCode.Created);
        await ExpectProblemAsync(PostAsync(admin, $"{Approvals}/{IdOf(toFail)}/approve", new { version = VersionOf(toFail) }), 422, "insufficient-stock");
        var failed = Assert.Single(await NotificationsAsync($"approval:{IdOf(toFail)}:decided"));
        Assert.Equal(("Stock adjustment failed", "/stock/adjustments?status=failed"), (failed.Title, failed.Link));
        Assert.Contains(" Reason: Not enough stock at approval", failed.Body, StringComparison.Ordinal);
        Assert.Equal(2, MailsTo(staffEmail).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-157")]
    public async Task ApprovalRequested_ReachesAnInvitedCompanyAdmin_ButNotADeactivatedOne()
    {
        // A company has one Company Admin (ux_users_company_admin), so its status is changed between the requests.
        var (admin, _, itemId) = await ProductAsync();
        await OpenAsync(admin, itemId, Batch(200, unitCost: 100));
        var staff = await StaffWithAsync("stock:view", "stock:edit");

        await Factory.ExecuteAsOwnerAsync($"update users set status = 'invited' where id = '{AshaId}'");
        var invited = await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        Assert.Equal(AshaId, Assert.Single(await NotificationsAsync($"approval:{Str(invited, "approvalRequestId")}:requested")).UserId);

        await Factory.ExecuteAsOwnerAsync($"update users set status = 'inactive' where id = '{AshaId}'");
        var deactivated = await ExpectAsync(AdjustAsync(staff, itemId, "reduce", 60), HttpStatusCode.Accepted);
        Assert.Empty(await NotificationsAsync($"approval:{Str(deactivated, "approvalRequestId")}:requested"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-157")]
    public async Task ApprovalDecisions_NotifyOnlyACurrentRequester_AndARolledBackApproveNobody()
    {
        var admin = await AsAsync(AshaId);
        var supplier = IdOf(await CreateAsync(admin, "/v1/suppliers", new { name = "Sample Mills", stateCode = "24" }));
        var itemId = await RawMaterialAsync(admin, CompanyA);
        var staffId = await AddStaffAsync(CompanyA, "Sita Staff", await AddRoleAsync(CompanyA, "Stock keeper", "stock:view", "stock:edit"));
        var staff = await AsAsync(staffId);

        // 100 × 60 = 6,000 above the default 5,000: waits.
        await ExpectAsync(AdjustAsync(staff, itemId, "add", 100, newHolding: new { number = "LOT-GONE", quantity = 100, unitCost = 60, supplierId = supplier }), HttpStatusCode.Accepted);
        var request = await PendingAsync(admin);
        var decidedKey = $"approval:{IdOf(request)}:decided";

        // An approve rolled back by stock-busy notifies nobody, and the request still waits.
        var mails = Factory.Emails.Sent.Count;
        await using (var holder = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString)))
        {
            await holder.OpenAsync();
            await using var transaction = await holder.BeginTransactionAsync();
            await using (var lockRow = new NpgsqlCommand($"select id from stock_items where id = '{itemId}' for update", holder, transaction))
            {
                await lockRow.ExecuteScalarAsync();
            }

            await ExpectProblemAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), 409, "stock-busy");
            await transaction.RollbackAsync();
        }

        Assert.Empty(await NotificationsAsync(decidedKey));
        Assert.Equal(mails, Factory.Emails.Sent.Count);
        request = await PendingAsync(admin);

        // The supplier is deactivated: approval-failed is committed with the requester's notification saying why.
        await Factory.ExecuteAsOwnerAsync($"update suppliers set active = false where id = '{supplier}'");
        await ExpectProblemAsync(PostAsync(admin, $"{Approvals}/{IdOf(request)}/approve", new { version = VersionOf(request) }), 422, "approval-failed");
        var failed = Assert.Single(await NotificationsAsync(decidedKey));
        Assert.Equal((staffId, "Stock adjustment failed", "/stock/adjustments?status=failed"), (failed.UserId, failed.Title, failed.Link));
        Assert.StartsWith("Your request to add 100 u3 of ", failed.Body, StringComparison.Ordinal);
        Assert.EndsWith(
            " (value ₹6,000.00) was approved but could not be posted. Reason: The batch, lot or supplier of the request is no longer available.",
            failed.Body,
            StringComparison.Ordinal);

        // A requester deactivated before the decision gets nothing.
        await ExpectAsync(AdjustAsync(staff, itemId, "add", 100, newHolding: new { number = "LOT-LATER", quantity = 100, unitCost = 60 }), HttpStatusCode.Accepted);
        var later = await PendingAsync(admin);
        await ChangeUserAsync(staffId, u => u.Deactivate());
        await ExpectAsync(admin.PostAsJsonAsync($"{Approvals}/{IdOf(later)}/reject", new { version = VersionOf(later), note = "Not needed now" }), HttpStatusCode.OK);
        Assert.Empty(await NotificationsAsync($"approval:{IdOf(later)}:decided"));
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

    private const string NotificationPreferences = "/v1/me/notification-preferences";

    private static async Task<JsonElement> PendingAsync(HttpClient admin) =>
        Assert.Single(await ItemsAsync(admin, $"{Approvals}?status=pending"));

    /// <summary>The notification rows whose dedupe key starts with <paramref name="keyPrefix"/>, of every company.</summary>
    private Task<List<Notification>> NotificationsAsync(string keyPrefix) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => EF.Functions.Like(n.DedupeKey!, keyPrefix + "%")).OrderBy(n => n.UserId).ToListAsync());

    private List<EmailMessage> MailsTo(string email) =>
        [.. Factory.Emails.Sent.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase))];
}
