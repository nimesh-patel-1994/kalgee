using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Companies;
using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>The platform dashboard and reports (TS-011 steps 3 and 4, REQ-013). The clock starts on 2026-11-15.</summary>
[Trait("Batch", "WB-1.2.3")]
[Trait("Scenario", "BE-T-084")]
public sealed class DashboardTests : BillingTestBase
{
    private const string Dashboard = "/v1/platform/dashboard";
    private const string Reports = "/v1/platform/reports";

    public DashboardTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task TenCompaniesSevenActiveThreeExpired_AreCountedAndTheEndingOnesListed()
    {
        var ids = new List<Guid> { CompanyA, CompanyB };
        ids.AddRange(await AddCompaniesAsync(8));
        var platform = await AsAsync(SuperAdminId);
        var monthly = await CreatePlanAsync(platform, "Monthly", Cycle("monthly", graceDays: 0));
        var yearly = await CreatePlanAsync(platform, "Yearly", Cycle("yearly", graceDays: 0));
        var weekly = await CreatePlanAsync(platform, "Weekly", Cycle("weekly", graceDays: 0));
        for (var i = 0; i < ids.Count; i++)
        {
            var (plan, cycle) = i < 3 ? (weekly, "weekly") : i < 8 ? (monthly, "monthly") : (yearly, "yearly");
            await ApplyAsync(platform, ids[i], "assign", plan, cycle);
        }

        // 2026-12-10: the weekly ones are over, the monthly ones end on 12-14.
        SetDay(25);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);

        var dashboard = await ExpectAsync(platform.GetAsync(Dashboard), HttpStatusCode.OK);

        Assert.Equal((10, 0, 7, 3, 0), Counts(dashboard));
        var expiring = dashboard.GetProperty("expiringSoon").EnumerateArray().ToList();
        Assert.Equal(ids.Skip(3).Take(5).Order(), expiring.Select(e => e.GetProperty("companyId").GetGuid()).Order());
        Assert.All(expiring, e => Assert.Equal(("Monthly", "2026-12-14"), (Text(e, "planName"), Text(e, "endDate"))));
        var signups = dashboard.GetProperty("newSignups").EnumerateArray().Select(m => (Text(m, "month"), m.GetProperty("count").GetInt32())).ToList();
        Assert.Equal(12, signups.Count);
        Assert.Equal(("2026-01", 0), signups[0]);
        Assert.Equal([("2026-11", 10), ("2026-12", 0)], signups.TakeLast(2));
        Assert.Empty(dashboard.GetProperty("revenueByPlan").EnumerateArray());

        // Four days ahead reaches 12-14, three days do not.
        Assert.Equal(5, (await ExpectAsync(platform.GetAsync($"{Dashboard}?days=4"), HttpStatusCode.OK)).GetProperty("expiringSoon").GetArrayLength());
        Assert.Equal(0, (await ExpectAsync(platform.GetAsync($"{Dashboard}?days=3"), HttpStatusCode.OK)).GetProperty("expiringSoon").GetArrayLength());
    }

    [Fact]
    public async Task ManualSuspensionsCountApart_AndDeletedCompaniesNotAtAll()
    {
        var extra = await AddCompaniesAsync(2);
        var platform = await AsAsync(SuperAdminId);
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        await ApplyAsync(platform, extra[0], "assign", await CreatePlanAsync(platform, "Weekly", Cycle("weekly", graceDays: 0)), "weekly");
        await ExpectAsync(platform.DeleteAsync($"{Platform}/{extra[1]}?confirmName=Company%202"), HttpStatusCode.NoContent);
        SetDay(10);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);

        var dashboard = await ExpectAsync(platform.GetAsync(Dashboard), HttpStatusCode.OK);

        // B active, the subscription's one expired, A suspended by hand.
        Assert.Equal((3, 0, 1, 1, 1), Counts(dashboard));
    }

    [Fact]
    public async Task Revenue_IsTheTaxableValueOfPaidInvoicesUnderThePlanOfThatTime()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        var starter = await CreatePlanAsync(platform, "Starter", Cycle(price: 1000));
        var growth = await CreatePlanAsync(platform, "Growth", Cycle(price: 2500));
        await ApplyAsync(platform, CompanyA, "assign", starter);
        await ApplyAsync(platform, CompanyB, "assign", growth);
        await PayAsync(platform, await IssuedAsync(platform, CompanyA, "2026-12-15"));
        await PayAsync(platform, await IssuedAsync(platform, CompanyB, "2026-12-15"));
        // Never paid, so never revenue.
        await IssuedAsync(platform, CompanyB, "2027-01-15");
        // A later change of plan does not move the money already taken.
        Advance(TimeSpan.FromMinutes(1));
        await ApplyAsync(platform, CompanyA, "upgrade", growth, "monthly");

        var dashboard = await ExpectAsync(platform.GetAsync(Dashboard), HttpStatusCode.OK);

        Assert.Equal(
            [("Growth", 2500m), ("Starter", 1000m)],
            dashboard.GetProperty("revenueByPlan").EnumerateArray().Select(r => (Text(r, "planName"), Money(r, "taxableValue"))));
        var outside = await ExpectAsync(platform.GetAsync($"{Dashboard}?from=2026-10-01&to=2026-11-14"), HttpStatusCode.OK);
        Assert.Empty(outside.GetProperty("revenueByPlan").EnumerateArray());
        var report = await ExpectAsync(platform.GetAsync($"{Reports}/revenue?from=2026-10-01&to=2026-11-30"), HttpStatusCode.OK);
        Assert.Equal(("revenue", "2026-10-01", "2026-11-30"), (Text(report, "report"), Text(report, "from"), Text(report, "to")));
        Assert.Equal([("2026-10", 0m, 0), ("2026-11", 3500m, 2)], Rows(report));
    }

    [Fact]
    public async Task ChurnAndPlanDistribution_FollowTheSubscriptionHistory()
    {
        var extra = await AddCompaniesAsync(2);
        var platform = await AsAsync(SuperAdminId);
        var monthly = await CreatePlanAsync(platform, "Monthly", Cycle("monthly", graceDays: 0));
        var weekly = await CreatePlanAsync(platform, "Weekly", Cycle("weekly", graceDays: 0));
        // Current on 12-01: A, B and one more; the fourth runs for a week and is over before December.
        await ApplyAsync(platform, CompanyA, "assign", monthly);
        await ApplyAsync(platform, CompanyB, "assign", monthly);
        await ApplyAsync(platform, extra[0], "assign", await CreatePlanAsync(platform, "Yearly", Cycle("yearly")), "yearly");
        await ApplyAsync(platform, extra[1], "assign", weekly, "weekly");
        SetDay(8);
        await RunExpiryJobAsync();
        // 2026-12-20: the two monthly ones ended on 12-14.
        SetDay(35);
        await RunExpiryJobAsync();
        platform = await AsAsync(SuperAdminId);

        var churn = await ExpectAsync(platform.GetAsync($"{Reports}/churn?from=2026-11-20&to=2026-12-31"), HttpStatusCode.OK);
        var atNovemberEnd = await ExpectAsync(platform.GetAsync($"{Reports}/plan-distribution?from=2026-11-01&to=2026-11-30"), HttpStatusCode.OK);
        var atYearEnd = await ExpectAsync(platform.GetAsync($"{Reports}/plan-distribution?from=2026-12-01&to=2026-12-31"), HttpStatusCode.OK);

        // November: nothing was current when it began. December: 2 of 3.
        Assert.Equal([("2026-11", 0m, 1), ("2026-12", 0.6667m, 2)], Rows(churn));
        Assert.Equal([("Monthly", 0.6667m, 2), ("Yearly", 0.3333m, 1)], Rows(atNovemberEnd));
        Assert.Equal([("Yearly", 1m, 1)], Rows(atYearEnd));
    }

    [Theory]
    [InlineData("/v1/platform/dashboard?days=0")]
    [InlineData("/v1/platform/dashboard?days=91")]
    [InlineData("/v1/platform/dashboard?from=2026-11-02&to=2026-11-01")]
    [InlineData("/v1/platform/dashboard?from=2025-01-01&to=2026-11-01")]
    [InlineData("/v1/platform/reports/profit?from=2026-11-01&to=2026-11-30")]
    [InlineData("/v1/platform/reports/revenue?from=2026-11-30&to=2026-11-01")]
    [InlineData("/v1/platform/reports/churn?from=0001-01-01&to=0001-02-01")]
    public async Task FiguresOutsideTheAllowedRanges_AreRefused(string url)
    {
        var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(platform.GetAsync(url), 400, "validation-failed");
    }

    [Fact]
    public async Task Figures_AreForTheSuperAdminOnly()
    {
        var admin = await AsAsync(AshaId);

        await ExpectProblemAsync(admin.GetAsync(Dashboard), 403, "forbidden");
        await ExpectProblemAsync(admin.GetAsync($"{Reports}/revenue?from=2026-11-01&to=2026-11-30"), 403, "forbidden");
    }

    private static (int Total, int Trial, int Active, int Expired, int Suspended) Counts(JsonElement d) =>
        (Number(d, "totalCompanies"), Number(d, "trialCompanies"), Number(d, "activeCompanies"), Number(d, "expiredCompanies"), Number(d, "suspendedCompanies"));

    private static int Number(JsonElement element, string property) => element.GetProperty(property).GetInt32();

    private static List<(string, decimal, int)> Rows(JsonElement report) =>
        [.. report.GetProperty("rows").EnumerateArray().Select(r => (Text(r, "label"), Money(r, "value"), Number(r, "count")))];

    private static async Task PayAsync(HttpClient platform, JsonElement invoice)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{invoice.GetProperty("id").GetGuid()}/payments")
        {
            Content = JsonContent.Create(new { method = "cash", reference = "TEST-REF-1", paidOn = "2026-11-15", amount = Money(invoice, "total") }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(platform.SendAsync(request), HttpStatusCode.Created);
    }

    /// <summary>Active companies "Company 1" and so on, made now.</summary>
    private Task<List<Guid>> AddCompaniesAsync(int count) => InScopeAsync(async services =>
    {
        var db = (TestDbContext)services.GetService(typeof(TestDbContext))!;
        var companies = Enumerable.Range(1, count)
            .Select(i => TestCompanies.New($"Company {i}", CompanyStatus.Active, "24", $"COMPA{i:0000}C"))
            .ToList();
        db.Companies.AddRange(companies);
        await db.SaveChangesAsync();
        return companies.Select(c => c.Id).ToList();
    });
}
