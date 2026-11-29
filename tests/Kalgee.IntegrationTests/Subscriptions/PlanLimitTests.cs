using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Plan limits and module gating through the API (TS-009 steps 1 and 2, REQ-010, REQ-008).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class PlanLimitTests : SubscriptionTestBase
{
    private const string ProductsProbe = "/v1/test-modules/products";

    private Guid _roleId;

    public PlanLimitTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-079")]
    public async Task CreatingTheSixthStaff_OnAPlanWithFive_IsRefusedWithTheLimitAndAnUpgradeHint()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Five", Cycle(maxStaff: 5)));
        var admin = await AsAsync(AshaId);
        for (var i = 1; i <= 5; i++)
        {
            await ExpectAsync(CreateStaffAsync(admin, i), HttpStatusCode.Created);
        }

        var emails = Factory.Emails.Sent.Count;
        var problem = await ExpectAsync(CreateStaffAsync(admin, 6), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("plan-limit-reached", Text(problem, "code"));
        Assert.Equal(
            ("staff", 5, 5),
            (Text(problem, "limit"), problem.GetProperty("used").GetInt32(), problem.GetProperty("max").GetInt32()));
        Assert.Contains("Upgrade", Text(problem, "upgradeHint"), StringComparison.Ordinal);
        Assert.Equal(5, await ActiveStaffAsync(CompanyA));
        var usage = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/usage"), HttpStatusCode.OK);
        Assert.Equal((5, 100), (usage.GetProperty("maxStaff").GetInt32(), usage.GetProperty("maxProducts").GetInt32()));
        Assert.Equal(emails, Factory.Emails.Sent.Count);

        // Another company, without a subscription, has no limit.
        var otherRole = await AddRoleAsync(CompanyB, "Viewer", "staff:view");
        await ExpectAsync(CreateStaffAsync(await AsAsync(ChitraId), 7, otherRole), HttpStatusCode.Created);

        // An upgrade applies at once.
        await ApplyAsync(platform, CompanyA, "upgrade", await CreatePlanAsync(platform, "Ten", Cycle(maxStaff: 10)));
        await ExpectAsync(CreateStaffAsync(admin, 6), HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "BE-T-127")]
    public async Task ParallelCreates_AtFourOfFive_LetExactlyOneThrough()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Five", Cycle(maxStaff: 5)));
        var admin = await AsAsync(AshaId);
        for (var i = 1; i <= 4; i++)
        {
            await ExpectAsync(CreateStaffAsync(admin, i), HttpStatusCode.Created);
        }

        var responses = await Task.WhenAll(Enumerable.Range(5, 6).Select(i => CreateStaffAsync(admin, i)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(response, 422, "plan-limit-reached");
        }

        Assert.Equal(5, await ActiveStaffAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-127")]
    public async Task Reactivating_AtTheLimit_IsRefused_AndADowngradeRemovesNobody()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Five", Cycle(maxStaff: 5)));
        var admin = await AsAsync(AshaId);
        var first = await ExpectAsync(CreateStaffAsync(admin, 1), HttpStatusCode.Created);
        var route = $"/v1/staff/{first.GetProperty("id").GetGuid()}";
        var deactivated = await ExpectAsync(
            admin.PostAsJsonAsync($"{route}/deactivate", new { version = first.GetProperty("version").GetInt64() }), HttpStatusCode.OK);
        for (var i = 2; i <= 6; i++)
        {
            await ExpectAsync(CreateStaffAsync(admin, i), HttpStatusCode.Created);
        }

        var version = new { version = deactivated.GetProperty("version").GetInt64() };
        await ExpectProblemAsync(admin.PostAsJsonAsync($"{route}/activate", version), 422, "plan-limit-reached");

        await ApplyAsync(platform, CompanyA, "downgrade", await CreatePlanAsync(platform, "Two", Cycle(maxStaff: 2)));
        Assert.Equal(5, await ActiveStaffAsync(CompanyA));
        var problem = await ExpectAsync(CreateStaffAsync(admin, 7), HttpStatusCode.UnprocessableEntity);
        Assert.Equal((5, 2), (problem.GetProperty("used").GetInt32(), problem.GetProperty("max").GetInt32()));

        await ApplyAsync(platform, CompanyA, "upgrade", await CreatePlanAsync(platform, "Six", Cycle(maxStaff: 6)));
        await ExpectAsync(admin.PostAsJsonAsync($"{route}/activate", version), HttpStatusCode.OK);
        Assert.Equal(6, await ActiveStaffAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-127")]
    public async Task AModuleNotInThePlan_IsRefused_AndEcommerceModulesAreAbsent()
    {
        var platform = await AsAsync(SuperAdminId);
        var admin = await AsAsync(AshaId);
        // Without a subscription every module is enabled; this also caches the permissions that the assignment must replace.
        await ExpectAsync(admin.GetAsync(ProductsProbe), HttpStatusCode.NoContent);

        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Stock", Cycle(ecommerce: false, modules: ["stock"])));

        await ExpectProblemAsync(admin.GetAsync(ProductsProbe), 403, "forbidden");
        var (acting, _) = await LoginAsAsync(platform, CompanyA);
        await ExpectProblemAsync(acting.GetAsync(ProductsProbe), 403, "forbidden");
        var mine = await ExpectAsync(admin.GetAsync("/v1/me/permissions"), HttpStatusCode.OK);
        string[] expected = ["staff", "roles", "audit", "stock"];
        Assert.Equal(expected, mine.GetProperty("enabledModules").EnumerateArray().Select(m => m.GetString()));
        Assert.Equal(expected, mine.GetProperty("permissions").EnumerateArray().Select(p => Text(p, "module")).Order(StringComparer.Ordinal).OrderBy(m => Array.IndexOf(expected, m)));
        await ExpectAsync(admin.GetAsync("/v1/staff"), HttpStatusCode.OK);
        await ExpectAsync((await AsAsync(ChitraId)).GetAsync(ProductsProbe), HttpStatusCode.NoContent);

        await ApplyAsync(platform, CompanyA, "upgrade", await CreatePlanAsync(platform, "Products", Cycle(modules: ["products"])));
        await ExpectAsync(admin.GetAsync(ProductsProbe), HttpStatusCode.NoContent);
    }

    private async Task<HttpResponseMessage> CreateStaffAsync(HttpClient admin, int number, Guid? roleId = null) =>
        await admin.PostAsJsonAsync("/v1/staff", new { fullName = $"Staff {number}", email = $"limit.staff{number}@example.test", roleIds = new[] { roleId ?? _roleId } });

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _roleId = await AddRoleAsync(CompanyA, "Viewer", "staff:view");
    }

    private Task<int> ActiveStaffAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters()
            .CountAsync(u => u.CompanyId == companyId && u.RoleKind == RoleKind.Staff && u.Status != UserStatus.Inactive));
}
