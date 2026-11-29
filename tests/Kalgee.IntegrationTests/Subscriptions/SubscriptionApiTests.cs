using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Subscription actions, snapshot and history through the API (TS-008 steps 2 to 5, REQ-009).</summary>
[Trait("Batch", "WB-1.2.1")]
[Trait("Scenario", "BE-T-077")]
public sealed class SubscriptionApiTests : SubscriptionTestBase
{
    public SubscriptionApiTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task Upgrade_MidCycle_AppliesTheNewLimitsAtOnceAndIsInTheHistory()
    {
        var platform = await AsAsync(SuperAdminId);
        var small = await CreatePlanAsync(platform, "Small", Cycle(maxStaff: 5));
        var large = await CreatePlanAsync(platform, "Large", Cycle(price: 1999, maxStaff: 50, modules: ["products", "stock"]));
        var before = await ApplyAsync(platform, CompanyA, "assign", small);
        SetDay(10);
        platform = await AsAsync(SuperAdminId);

        var after = await ApplyAsync(platform, CompanyA, "upgrade", large);

        Assert.Equal(("Large", "active", 1999m), (Text(after, "planName"), Text(after, "status"), after.GetProperty("price").GetDecimal()));
        Assert.Equal(50, after.GetProperty("limits").GetProperty("maxStaff").GetInt32());
        Assert.Equal(["products", "stock"], after.GetProperty("limits").GetProperty("modules").EnumerateArray().Select(m => m.GetString()));
        Assert.Equal((Text(before, "startDate"), Text(before, "endDate")), (Text(after, "startDate"), Text(after, "endDate")));
        var read = await ExpectAsync(platform.GetAsync(SubscriptionRoute(CompanyA)), HttpStatusCode.OK);
        Assert.Equal(large, read.GetProperty("subscription").GetProperty("planId").GetGuid());

        var events = await EventsAsync(platform, CompanyA);
        Assert.Equal(["upgrade", "assign"], events.Select(e => Text(e, "action")));
        Assert.Equal(
            ("active", "active", "Large", "Sam Super", "Support request: upgrade", "2026-12-14"),
            (Text(events[0], "fromStatus"), Text(events[0], "toStatus"), Text(events[0], "planName"), Text(events[0], "actorName"), Text(events[0], "reason"), Text(events[0], "endDate")));
        Assert.Equal(JsonValueKind.Null, events[1].GetProperty("fromStatus").ValueKind);
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "subscription" && a.Action == "update" && a.CompanyId == CompanyA && a.ActorUserId == SuperAdminId);

        var downgraded = await ApplyAsync(platform, CompanyA, "downgrade", small);
        Assert.Equal(5, downgraded.GetProperty("limits").GetProperty("maxStaff").GetInt32());
    }

    [Fact]
    public async Task NoPlan_IsEmpty_AndAssigningATrialSetsTheCompanyStatus()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(trialDays: 14));
        var empty = await ExpectAsync(platform.GetAsync(SubscriptionRoute(CompanyA)), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("subscription").ValueKind);
        Assert.Empty(await EventsAsync(platform, CompanyA));

        var subscription = await ApplyAsync(platform, CompanyA, "assign", plan);

        Assert.Equal(("trial", "2026-11-15", "2026-11-28"), (Text(subscription, "status"), Text(subscription, "startDate"), Text(subscription, "endDate")));
        Assert.False(subscription.GetProperty("cancelAtEnd").GetBoolean());
        Assert.Equal(JsonValueKind.Null, subscription.GetProperty("pausedOn").ValueKind);
        Assert.Equal(CompanyStatus.Trial, (await CompanyRowAsync(CompanyA)).Status);
        var history = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/status-history"), HttpStatusCode.OK);
        var entry = Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.Equal(("active", "trial", "Sam Super"), (Text(entry, "fromStatus"), Text(entry, "toStatus"), Text(entry, "changedByName")));
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "assign", reason = "Again", planId = plan, cycle = "monthly" }), 409, "subscription-exists");
    }

    [Fact]
    public async Task EditingAPlan_ChangesNoRunningSubscriptionUntilItIsRenewed()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(price: 499, maxStaff: 5));
        await ApplyAsync(platform, CompanyA, "assign", plan);
        var version = (await ExpectAsync(platform.GetAsync($"{Plans}/{plan}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectAsync(
            platform.PutAsJsonAsync($"{Plans}/{plan}", new { name = "Starter", planType = "inventory", version, cycles = new[] { Cycle(price: 699, graceDays: 7, maxStaff: 8) } }),
            HttpStatusCode.OK);

        var running = (await ExpectAsync(platform.GetAsync(SubscriptionRoute(CompanyA)), HttpStatusCode.OK)).GetProperty("subscription");
        var renewed = await ApplyAsync(platform, CompanyA, "renew");

        Assert.Equal((499m, 3, 5), Terms(running));
        Assert.Equal((699m, 7, 8), Terms(renewed));
        Assert.Equal(("2026-12-14", "2027-01-14"), (Text(running, "endDate"), Text(renewed, "endDate")));
    }

    [Fact]
    public async Task PauseResumeAndCancel_FollowTheStateMachine()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        await ApplyAsync(platform, CompanyA, "assign", plan);

        var paused = await ApplyAsync(platform, CompanyA, "pause");
        Assert.Equal(("paused", "2026-11-15"), (Text(paused, "status"), Text(paused, "pausedOn")));
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "renew", reason = "While paused" }), 422, "invalid-subscription-action");
        SetDay(10);
        platform = await AsAsync(SuperAdminId);
        var resumed = await ApplyAsync(platform, CompanyA, "resume");
        Assert.Equal(("active", "2026-12-24"), (Text(resumed, "status"), Text(resumed, "endDate")));
        var cancelled = await ApplyAsync(platform, CompanyA, "cancel");
        Assert.True(cancelled.GetProperty("cancelAtEnd").GetBoolean());
        Assert.Equal("active", Text(cancelled, "status"));
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "cancel", reason = "Again" }), 422, "invalid-subscription-action");
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "resume", reason = "Not paused" }), 422, "invalid-subscription-action");
        Assert.Equal(["cancel", "resume", "pause", "assign"], (await EventsAsync(platform, CompanyA)).Select(e => Text(e, "action")));
    }

    [Fact]
    public async Task Actions_RefuseWhatCannotBeApplied()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        var archived = await CreatePlanAsync(platform, "Old");
        var version = (await ExpectAsync(platform.GetAsync($"{Plans}/{archived}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectAsync(platform.PostAsJsonAsync($"{Plans}/{archived}/archive", new { version }), HttpStatusCode.OK);

        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "renew", reason = "Nothing to renew" }), 422, "invalid-subscription-action");
        await ExpectProblemAsync(Assign(archived), 422, "plan-archived");
        await ExpectProblemAsync(Assign(Guid.NewGuid()), 404, "not-found");
        await ExpectProblemAsync(Assign(plan, "weekly"), 400, "validation-failed");
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "assign", reason = "No plan" }), 400, "validation-failed");
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "assign", reason = "  ", planId = plan, cycle = "monthly" }), 400, "validation-failed");
        await ExpectProblemAsync(
            ActAsync(platform, CompanyA, new { action = "assign", reason = "Long over", planId = plan, cycle = "monthly", startDate = "2026-01-01" }), 400, "validation-failed");
        await ExpectProblemAsync(
            ActAsync(platform, CompanyA, new { action = "assign", reason = "Far away", planId = plan, cycle = "monthly", startDate = "9999-12-31" }), 400, "validation-failed");
        await ExpectProblemAsync(ActAsync(platform, Guid.NewGuid(), new { action = "renew", reason = "Unknown" }), 404, "not-found");
        await ExpectProblemAsync(platform.GetAsync(SubscriptionRoute(Guid.NewGuid())), 404, "not-found");
        await ExpectProblemAsync(platform.GetAsync($"{SubscriptionRoute(Guid.NewGuid())}/events"), 404, "not-found");
        await ExpectProblemAsync(platform.GetAsync($"{SubscriptionRoute(CompanyA)}/events?pageSize=101"), 400, "validation-failed");
        Assert.Empty(await EventRowsAsync(CompanyA));

        var current = await ApplyAsync(platform, CompanyA, "assign", plan, startDate: "2026-11-01");
        Assert.Equal("2026-11-30", Text(current, "endDate"));
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "upgrade", reason = "To the old plan", planId = archived }), 422, "plan-archived");
        var stale = current.GetProperty("version").GetInt64();
        await ExpectAsync(ActAsync(platform, CompanyA, new { action = "renew", reason = "Paid", version = stale }), HttpStatusCode.OK);
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "renew", reason = "Paid twice", version = stale }), 409, "conflict-version");

        await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);
        await ExpectProblemAsync(ActAsync(platform, CompanyA, new { action = "renew", reason = "Deleted" }), 404, "not-found");

        Task<HttpResponseMessage> Assign(Guid planId, string cycle = "monthly") =>
            ActAsync(platform, CompanyA, new { action = "assign", reason = "New plan", planId, cycle });
    }

    [Fact]
    public async Task Action_RepeatedWithTheSameKey_IsAppliedOnce()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        await ApplyAsync(platform, CompanyA, "assign", plan);
        var key = Guid.NewGuid().ToString();

        var ends = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{SubscriptionRoute(CompanyA)}/actions")
            {
                Content = JsonContent.Create(new { action = "renew", reason = "Paid" }),
            };
            request.Headers.Add("Idempotency-Key", key);
            ends.Add(Text((await ExpectAsync(platform.SendAsync(request), HttpStatusCode.OK)).GetProperty("subscription"), "endDate"));
        }

        Assert.Equal(["2027-01-14", "2027-01-14"], ends);
        Assert.Equal(2, (await EventRowsAsync(CompanyA)).Count);
    }

    [Fact]
    public async Task Assign_Concurrently_LeavesOneCurrentSubscription()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(trialDays: 7));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => ActAsync(platform, CompanyA, new { action = "assign", reason = "Racing", planId = plan, cycle = "monthly" })));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            await AssertProblemAsync(response, 409, "subscription-exists");
        }

        Assert.Single(await EventRowsAsync(CompanyA));
    }

    [Fact]
    public async Task Action_WhenTheAuditTrailCannotBeWritten_SavesNothing()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(trialDays: 7));
        await Factory.ExecuteAsOwnerAsync("""
            create function refuse_subscription_audit() returns trigger language plpgsql as $$
            begin
                if new.entity_type = 'subscription' then raise exception 'no audit'; end if;
                return new;
            end $$;
            create trigger trg_refuse_subscription_audit before insert on audit_log for each row execute function refuse_subscription_audit();
            """);

        using var response = await ActAsync(platform, CompanyA, new { action = "assign", reason = "New plan", planId = plan, cycle = "monthly" });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(await EventRowsAsync(CompanyA));
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
    }

    [Theory]
    [InlineData("update subscription_events set reason = 'changed'")]
    [InlineData("delete from subscription_events")]
    [InlineData("truncate subscription_events")]
    public async Task History_CannotBeChangedByTheApplicationRole(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private static (decimal Price, int GraceDays, int MaxStaff) Terms(JsonElement subscription) => (
        subscription.GetProperty("price").GetDecimal(),
        subscription.GetProperty("graceDays").GetInt32(),
        subscription.GetProperty("limits").GetProperty("maxStaff").GetInt32());
}
