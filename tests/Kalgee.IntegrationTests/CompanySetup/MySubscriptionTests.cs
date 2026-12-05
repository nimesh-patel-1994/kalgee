using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The subscription of a company as its Admin sees it (TS-012 step 10).</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Scenario", "BE-T-093")]
public sealed class MySubscriptionTests : SubscriptionTestBase
{
    private const string Subscription = "/v1/company/subscription";

    public MySubscriptionTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task TheAdminSeesThePlan_ThreeOfFiveStaff_AndTheRenewalDate()
    {
        var platform = await AsAsync(SuperAdminId);
        var admin = await AsAsync(AshaId);
        var none = await ExpectAsync(admin.GetAsync(Subscription), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("subscription").ValueKind);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("renewalDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("usage").GetProperty("staff").GetProperty("max").ValueKind);

        var assigned = await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Five", Cycle(maxStaff: 5)));
        var roleId = await AddRoleAsync(CompanyA, "Viewer", "staff:view");
        var staffId = await AddStaffAsync(CompanyA, "First Active", roleId);
        await AddStaffAsync(CompanyA, "Second Active", roleId);
        await AddUserAsync(CompanyA, RoleKind.Staff, "Still Invited", "still.invited@example.test", null, activate: false);
        var leaver = await AddStaffAsync(CompanyA, "Left Already", roleId);
        var version = (await ExpectAsync(admin.GetAsync($"/v1/staff/{leaver}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectAsync(admin.PostAsJsonAsync($"/v1/staff/{leaver}/deactivate", new { version }), HttpStatusCode.OK);
        await UploadAsync(admin);

        var mine = await ExpectAsync(admin.GetAsync(Subscription), HttpStatusCode.OK);

        var usage = mine.GetProperty("usage");
        Assert.Equal((3, 5), (Used(usage, "staff"), usage.GetProperty("staff").GetProperty("max").GetInt32()));
        Assert.Equal((0, 100), (Used(usage, "products"), usage.GetProperty("products").GetProperty("max").GetInt32()));
        Assert.Equal(0, Used(usage, "ordersThisMonth"));
        Assert.Equal(1024, usage.GetProperty("storageBytes").GetInt64());
        var subscription = mine.GetProperty("subscription");
        Assert.Equal("Five", Text(subscription, "planName"));
        var end = DateOnly.ParseExact(Text(assigned, "endDate"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(end.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Text(mine, "renewalDate"));

        var staff = await AsAsync(staffId);
        await ExpectProblemAsync(staff.GetAsync(Subscription), 403, "forbidden");
        // Another company sees its own: no subscription, and its one staff member.
        var other = await ExpectAsync((await AsAsync(ChitraId)).GetAsync(Subscription), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, other.GetProperty("subscription").ValueKind);
        Assert.Equal((1, 0), (Used(other.GetProperty("usage"), "staff"), other.GetProperty("usage").GetProperty("storageBytes").GetInt32()));

        await ApplyAsync(platform, CompanyA, "pause");
        Assert.Equal(JsonValueKind.Null, (await ExpectAsync(admin.GetAsync(Subscription), HttpStatusCode.OK)).GetProperty("renewalDate").ValueKind);
        await ApplyAsync(platform, CompanyA, "resume");
        await ApplyAsync(platform, CompanyA, "cancel");
        Assert.Equal(JsonValueKind.Null, (await ExpectAsync(admin.GetAsync(Subscription), HttpStatusCode.OK)).GetProperty("renewalDate").ValueKind);
    }

    [Fact]
    public async Task TheRenewalDateStaysThroughGrace_AndGoesWhenTheSubscriptionHasExpired()
    {
        var platform = await AsAsync(SuperAdminId);
        var assigned = await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Short", Cycle(graceDays: 3)));
        var end = DateOnly.ParseExact(Text(assigned, "endDate"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        SetDay(end.DayNumber - Today.DayNumber + 1);
        await RunExpiryJobAsync();
        var inGrace = await ExpectAsync((await AsAsync(AshaId)).GetAsync(Subscription), HttpStatusCode.OK);
        Assert.Equal("grace", Text(inGrace.GetProperty("subscription"), "status"));
        Assert.Equal(end.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Text(inGrace, "renewalDate"));

        // The expiry job would also suspend the company and end its sessions, so only the subscription is set to expired here.
        await InScopeAsync(services => services.GetRequiredService<TestDbContext>().Subscriptions.IgnoreQueryFilters()
            .Where(s => s.CompanyId == CompanyA).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SubscriptionStatus.Expired)));
        var over = await ExpectAsync((await AsAsync(AshaId)).GetAsync(Subscription), HttpStatusCode.OK);
        Assert.Equal("expired", Text(over.GetProperty("subscription"), "status"));
        Assert.Equal(JsonValueKind.Null, over.GetProperty("renewalDate").ValueKind);
    }

    private static int Used(JsonElement usage, string meter) => usage.GetProperty(meter).GetProperty("used").GetInt32();
}
