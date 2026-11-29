using System.Net;

using Kalgee.Domain.Usage;
using Kalgee.Infrastructure.Usage;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Fair use and request metering per company (TS-009 steps 3 and 4, REQ-010, SEC-013).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class CompanyRateLimitTests : SubscriptionTestBase
{
    private const int Burst = 5;

    public CompanyRateLimitTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-080")]
    public async Task CompanyOverItsRate_Gets429_WhileAnotherCompanyAndTheSuperAdminCarryOn()
    {
        var platform = await AsAsync(SuperAdminId);
        var a = await AsAsync(AshaId);
        var b = await AsAsync(ChitraId);

        for (var i = 0; i < Burst; i++)
        {
            await ExpectAsync(a.GetAsync("/v1/me"), HttpStatusCode.OK);
        }

        var refused = await a.GetAsync("/v1/me");
        await AssertProblemAsync(refused, 429, "rate-limited");
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);

        await ExpectAsync(b.GetAsync("/v1/me"), HttpStatusCode.OK);
        for (var i = 0; i < Burst + 2; i++)
        {
            await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}"), HttpStatusCode.OK);
        }

        using var anonymous = Anonymous();
        await ExpectAsync(anonymous.GetAsync("/health"), HttpStatusCode.OK);
        await ExpectAsync(a.GetAsync("/health"), HttpStatusCode.OK);

        // A 'login as' token spends the company's bucket.
        var (impersonating, _) = await LoginAsAsync(platform, CompanyA);
        using var asCompany = impersonating;
        await AssertProblemAsync(await asCompany.GetAsync("/v1/staff"), 429, "rate-limited");
    }

    [Fact]
    [Trait("Scenario", "BE-T-080")]
    public async Task TheRateOfThePlanCycle_ReplacesTheDefault()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Quick", new
        {
            cycle = "monthly",
            price = 499,
            trialDays = 0,
            graceDays = 3,
            apiRequestsPerMinute = 60,
            ecommerce = false,
            modules = new[] { "products" },
        });
        await ApplyAsync(platform, CompanyA, "assign", plan);
        var a = await AsAsync(AshaId);

        var response = await a.GetAsync("/v1/me");
        for (var i = 0; i < 50 && response.StatusCode == HttpStatusCode.OK; i++)
        {
            response = await a.GetAsync("/v1/me");
        }

        // One request a second comes back, not one a minute.
        await AssertProblemAsync(response, 429, "rate-limited");
        Assert.Equal(1, response.Headers.RetryAfter!.Delta!.Value.TotalSeconds);
    }

    [Fact]
    [Trait("Scenario", "BE-T-128")]
    public async Task FlushedCounter_EqualsTheAdmittedRequestsOfEachCompany()
    {
        var platform = await AsAsync(SuperAdminId);
        var a = await AsAsync(AshaId);
        var b = await AsAsync(ChitraId);
        var flush = Factory.Services.GetRequiredService<UsageFlushService>();

        await ExpectAsync(a.GetAsync("/v1/me"), HttpStatusCode.OK);
        await ExpectAsync(a.GetAsync("/v1/me"), HttpStatusCode.OK);
        await flush.FlushAsync(CancellationToken.None);
        for (var i = 2; i < Burst; i++)
        {
            await ExpectAsync(a.GetAsync("/v1/me"), HttpStatusCode.OK);
        }

        await AssertProblemAsync(await a.GetAsync("/v1/me"), 429, "rate-limited");
        await ExpectAsync(b.GetAsync("/v1/me"), HttpStatusCode.OK);
        await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}"), HttpStatusCode.OK);
        await flush.FlushAsync(CancellationToken.None);
        await flush.FlushAsync(CancellationToken.None);

        var rows = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().UsageCounters.IgnoreQueryFilters()
            .AsNoTracking().ToListAsync());
        Assert.All(rows, r => Assert.Equal((UsageCounter.ApiRequests, "2026-11"), (r.Metric, r.Period)));
        Assert.Equal(
            new Dictionary<Guid, long> { [CompanyA] = Burst, [CompanyB] = 1 },
            rows.ToDictionary(r => r.CompanyId, r => r.Value));
    }

    /// <summary>A small bucket that practically does not refill during a test.</summary>
    protected override void Configure(ApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        factory.Settings["CompanyRateLimit:Burst"] = $"{Burst}";
        factory.Settings["CompanyRateLimit:RequestsPerMinute"] = "1";
    }
}
