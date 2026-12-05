using System.Net;

using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>The job runner and the daily expiry, grace and suspension job (TS-008 steps 5 to 8).</summary>
[Trait("Batch", "WB-1.2.1")]
public sealed class ExpiryJobTests : SubscriptionTestBase
{
    /// <summary>A monthly period from this day ends today.</summary>
    private const string EndsToday = "2026-10-16";

    public ExpiryJobTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-078")]
    public async Task MonthlyPlanEndingToday_WithThreeGraceDays_SuspendsTheCompanyOnDayFour()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 3));
        Assert.Equal("2026-11-15", Text(await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday), "endDate"));

        await RunExpiryJobAsync();
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);

        foreach (var day in new[] { 1, 2, 3 })
        {
            SetDay(day);
            await RunExpiryJobAsync();
            Assert.Equal(CompanyStatus.Expired, (await CompanyRowAsync(CompanyA)).Status);
        }

        // In grace the users still sign in.
        var session = await SignInAsync(EmailA);

        SetDay(4);
        await RunExpiryJobAsync();

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        await ExpectProblemAsync(LoginResponseAsync(EmailA), 403, "company-suspended");
        Assert.Equal("company-suspended", (await SessionRowAsync(session.SessionId)).RevokeReason);
        platform = await AsAsync(SuperAdminId);
        var subscription = (await ExpectAsync(platform.GetAsync(SubscriptionRoute(CompanyA)), HttpStatusCode.OK)).GetProperty("subscription");
        Assert.Equal("expired", Text(subscription, "status"));
        var events = await EventRowsAsync(CompanyA);
        Assert.Equal(["assign", "grace", "expire"], events.Select(e => e.Action));
        Assert.All(events.Skip(1), e => Assert.Null(e.ActorUserId));
        var history = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().CompanyStatusHistory.IgnoreQueryFilters()
            .AsNoTracking().Where(h => h.CompanyId == CompanyA).OrderBy(h => h.ChangedAt).ToListAsync());
        Assert.Equal([CompanyStatus.Expired, CompanyStatus.Suspended], history.Select(h => h.ToStatus));
        Assert.All(history, h => Assert.Equal((StatusChangeSource.Subscription, (Guid?)null), (h.Source, h.ChangedBy)));
        var listed = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/status-history"), HttpStatusCode.OK);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, listed.GetProperty("items")[0].GetProperty("changedByName").ValueKind);
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "company" && a.Action == "status-change" && a.CompanyId == CompanyA && a.ActorUserId == null);
        var run = (await JobRunsAsync())[^1];
        Assert.Equal((SubscriptionExpiryJob.JobName, true, (string?)null), (run.Job, run.Succeeded, run.Error));
        Assert.NotNull(run.FinishedAt);
        Assert.Equal("""{"due": 1, "failed": 0, "changed": 1}""", run.Counts);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task RunTwiceOnOneDay_AddsNoSecondEvent()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(trialDays: 2));
        await ApplyAsync(platform, CompanyA, "assign", plan);
        SetDay(2);

        await RunExpiryJobAsync();
        await RunExpiryJobAsync();

        Assert.Equal(["assign", "grace"], (await EventRowsAsync(CompanyA)).Select(e => e.Action));
        Assert.Equal(CompanyStatus.Expired, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Equal(
            ["""{"due": 1, "failed": 0, "changed": 1}""", """{"due": 1, "failed": 0, "changed": 0}"""],
            (await JobRunsAsync()).Select(r => r.Counts));
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task OneCompanyFails_TheOthersAreStillProcessed()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        // Company A is due first.
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: "2026-10-16");
        await ApplyAsync(platform, CompanyB, "assign", plan, startDate: "2026-10-17");
        await Factory.ExecuteAsOwnerAsync($"update companies set timezone = 'Nowhere/Nothing' where id = '{CompanyA}'");
        SetDay(5);

        await RunExpiryJobAsync(expectSuccess: false);

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyB)).Status);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Single(await EventRowsAsync(CompanyA));
        var run = Assert.Single(await JobRunsAsync());
        Assert.False(run.Succeeded);
        Assert.Equal("""{"due": 2, "failed": 1, "changed": 1}""", run.Counts);
        Assert.Contains(nameof(TimeZoneNotFoundException), run.Error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task Renew_LiftsASubscriptionSuspensionButNotAManualOne()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        await ApplyAsync(platform, CompanyB, "assign", plan, startDate: EndsToday);
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        SetDay(1);

        await RunExpiryJobAsync();

        platform = await AsAsync(SuperAdminId);
        var renewedA = await ApplyAsync(platform, CompanyA, "renew");
        var renewedB = await ApplyAsync(platform, CompanyB, "renew");
        Assert.Equal(("active", "active"), (Text(renewedA, "status"), Text(renewedB, "status")));
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyB)).Status);
        await ExpectProblemAsync(LoginResponseAsync(EmailA), 403, "company-suspended");
        await SignInAsync(EmailB);
        // The manual suspension stays the Super Admin's to lift.
        await ExpectAsync(StatusAsync(platform, CompanyA, "reactivate"), HttpStatusCode.OK);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task Reactivate_AfterTheJobSuspendedForExpiry_IsRefused()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        SetDay(1);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "reactivate"), 422, "invalid-status-transition");

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task Reactivate_OfAManualSuspensionAfterTheGracePeriod_IsRefused()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 3));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        SetDay(4);
        platform = await AsAsync(SuperAdminId);

        // Refused already before the job has caught up, and after it.
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "reactivate"), 422, "invalid-status-transition");
        await RunExpiryJobAsync();
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "reactivate"), 422, "invalid-status-transition");

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task Reactivate_OfAManualSuspension_TakesTheStatusOfTheSubscription()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(trialDays: 2, graceDays: 3));
        foreach (var company in new[] { CompanyA, CompanyB })
        {
            await ApplyAsync(platform, company, "assign", plan);
            await ExpectAsync(StatusAsync(platform, company, "suspend"), HttpStatusCode.OK);
        }

        await ApplyAsync(platform, CompanyA, "renew");
        await ExpectAsync(StatusAsync(platform, CompanyA, "reactivate"), HttpStatusCode.OK);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);

        // The trial of the other one has ended and its grace period is running.
        SetDay(2);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);
        await ExpectAsync(StatusAsync(platform, CompanyB, "reactivate"), HttpStatusCode.OK);

        Assert.Equal(CompanyStatus.Expired, (await CompanyRowAsync(CompanyB)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task Pause_AfterTheEndDateBeforeTheJobRan_IsRefused()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        SetDay(1);
        platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(
            ActAsync(platform, CompanyA, new { action = "pause", reason = "Support request: pause" }), 422, "invalid-subscription-action");

        Assert.Single(await EventRowsAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task AssignAfterExpiry_LiftsTheSubscriptionSuspension()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        SetDay(1);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);

        var assigned = await ApplyAsync(platform, CompanyA, "assign", plan);

        Assert.Equal("active", Text(assigned, "status"));
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task CancelledAndPausedSubscriptions_EndOrStand()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 30));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        await ApplyAsync(platform, CompanyB, "assign", plan, startDate: EndsToday);
        await ApplyAsync(platform, CompanyA, "cancel");
        await ApplyAsync(platform, CompanyB, "pause");
        SetDay(1);

        await RunExpiryJobAsync();

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Equal("end", (await EventRowsAsync(CompanyA))[^1].Action);
        Assert.Equal(SubscriptionStatus.Cancelled, (await EventRowsAsync(CompanyA))[^1].ToStatus);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyB)).Status);
        Assert.Equal(["assign", "pause"], (await EventRowsAsync(CompanyB)).Select(e => e.Action));
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task TheDay_IsTheOneOfTheCompanyTimezone()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);

        // 23:59 and then 00:00 in Asia/Kolkata; both are 15 November in UTC.
        Factory.Clock.UtcNow = new DateTimeOffset(2026, 11, 15, 18, 29, 0, TimeSpan.Zero);
        await RunExpiryJobAsync();
        Assert.Single(await EventRowsAsync(CompanyA));
        Factory.Clock.UtcNow = new DateTimeOffset(2026, 11, 15, 18, 30, 0, TimeSpan.Zero);
        await RunExpiryJobAsync();

        Assert.Equal(["assign", "grace"], (await EventRowsAsync(CompanyA)).Select(e => e.Action));
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task CompaniesWithoutASubscriptionAndDeletedOnes_AreLeftAlone()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        await ApplyAsync(platform, CompanyA, "assign", plan, startDate: EndsToday);
        await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);
        SetDay(400);

        await RunExpiryJobAsync();

        Assert.Single(await EventRowsAsync(CompanyA));
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyB)).Status);
        Assert.Equal("""{"due": 0, "failed": 0, "changed": 0}""", Assert.Single(await JobRunsAsync()).Counts);
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task AJobAnotherInstanceIsRunning_IsSkipped()
    {
        var runner = Factory.Services.GetRequiredService<JobRunner>();
        // Not pooled: closing the connection must end its session, which is what releases the lock.
        var ownSession = new NpgsqlConnectionStringBuilder(Factory.ConnectionString) { Pooling = false }.ToString();
        await using (var connection = new NpgsqlConnection(ownSession))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("select pg_advisory_lock(hashtextextended(@name, 0))", connection);
            command.Parameters.AddWithValue("name", JobRunner.LockName(SubscriptionExpiryJob.JobName));
            await command.ExecuteNonQueryAsync();

            Assert.False(await runner.RunAsync(SubscriptionExpiryJob.JobName, CancellationToken.None));
            Assert.Empty(await JobRunsAsync());
        }

        // The other session has ended, so its lock is gone; a run releases its own.
        await RunExpiryJobAsync();
        await RunExpiryJobAsync();
    }
}

/// <summary>The scheduler of the running API starts the registered jobs by itself.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Batch", "WB-1.2.1")]
[Trait("Scenario", "BE-T-126")]
public sealed class JobSchedulerTests
{
    private readonly PostgresFixture _postgres;

    public JobSchedulerTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Start_RunsTheExpiryJobAsTheApplicationRole()
    {
        var connectionString = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(connectionString);
        await using var factory = new ApiFactory(connectionString, withTestModel: false) { RunJobScheduler = true };
        using var client = factory.CreateClient();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "select count(*) from job_runs where job = 'subscription-expiry' and succeeded and finished_at is not null", connection);
        var runs = 0L;
        for (var attempt = 0; attempt < 200 && runs == 0; attempt++)
        {
            await Task.Delay(50);
            runs = (long)(await command.ExecuteScalarAsync())!;
        }

        Assert.Equal(1, runs);
    }
}
