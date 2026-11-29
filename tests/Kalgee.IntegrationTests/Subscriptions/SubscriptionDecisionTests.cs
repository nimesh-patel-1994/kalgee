using System.Net;
using System.Net.Http.Json;

using Kalgee.Domain.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>The decisions of CHG-035 on start dates and on suspensions beside the subscription (TS-008 step 5).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class SubscriptionDecisionTests : SubscriptionTestBase
{
    public SubscriptionDecisionTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public async Task Assign_StartingAfterTheCompanysToday_IsRefusedOnStartDate()
    {
        // 00:00 on 16 November in Asia/Kolkata, still 15 November in UTC.
        Factory.Clock.UtcNow = new DateTimeOffset(2026, 11, 15, 18, 30, 0, TimeSpan.Zero);
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");

        var response = await ActAsync(platform, CompanyA, new { action = "assign", reason = "Later", planId = plan, cycle = "monthly", startDate = "2026-11-17" });

        Assert.Contains("\"startDate\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await ExpectProblemAsync(Task.FromResult(response), 400, "validation-failed");
        Assert.Empty(await EventRowsAsync(CompanyA));
        Assert.Equal("2026-11-16", Text(await ApplyAsync(platform, CompanyA, "assign", plan, startDate: "2026-11-16"), "startDate"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task ManualSuspension_OverASubscriptionSuspension_IsNotLiftedByARenewal()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 0));
        await ApplyAsync(platform, CompanyA, "assign", plan);
        SetDay(30);
        await RunExpiryJobAsync();
        var before = await CompanyRowAsync(CompanyA);
        Assert.Equal(CompanyStatus.Suspended, before.Status);
        platform = await AsAsync(SuperAdminId);

        await ExpectAsync(Suspend("Misuse"), HttpStatusCode.OK);
        await ExpectProblemAsync(Suspend("Again"), 422, "invalid-status-transition");
        Assert.NotEqual(before.Version, (await CompanyRowAsync(CompanyA)).Version);
        var renewed = await ApplyAsync(platform, CompanyA, "renew");

        Assert.Equal("active", Text(renewed, "status"));
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);

        Task<HttpResponseMessage> Suspend(string reason) =>
            platform.PostAsJsonAsync($"{Platform}/{CompanyA}/status", new { action = "suspend", reason });
    }

    [Fact]
    [Trait("Scenario", "BE-T-126")]
    public async Task ManualReactivation_WithAPausedSubscription_SetsTheCompanyActive()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter", Cycle(graceDays: 5));
        await ApplyAsync(platform, CompanyA, "assign", plan);
        await ApplyAsync(platform, CompanyA, "pause");
        // The status held before the suspension is not active, so only the new rule gives active.
        await InScopeAsync(services => services.GetRequiredService<TestDbContext>().Companies.Where(c => c.Id == CompanyA)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CompanyStatus.Trial)));
        var route = $"{Platform}/{CompanyA}/status";
        await ExpectAsync(platform.PostAsJsonAsync(route, new { action = "suspend", reason = "Check" }), HttpStatusCode.OK);

        var company = await ExpectAsync(platform.PostAsJsonAsync(route, new { action = "reactivate", reason = "Cleared" }), HttpStatusCode.OK);

        Assert.Equal("active", Text(company, "status"));
    }
}
