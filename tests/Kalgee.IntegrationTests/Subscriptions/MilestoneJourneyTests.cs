using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>
/// MS-1.2 integration (TS-020): one journey through the subscription lifecycle with the fake clock, the real jobs, the plan limit
/// and online payment through the fake gateway, then the milestone acceptance criteria, one test each.
/// </summary>
[Trait("Batch", "WB-1.2.4")]
public sealed class MilestoneJourneyTests : OnlinePaymentTestBase
{
    private const string AdminEmail = "gamma.admin@example.test";
    private const int TrialDays = 10;

    public MilestoneJourneyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-090")]
    public async Task Journey_TrialActiveExpiringGraceSuspended_AndPaymentsRenewIt()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SaveRazorpayKeysAsync(platform);
        var planId = await CreatePlanAsync(platform, "Journey", Cycle(price: 1000, trialDays: TrialDays, graceDays: 3, maxStaff: 5));

        // A new company starts as a trial; its Admin is invited, chooses a password and signs in.
        var companyId = Id(await CreateCompanyAsync(platform, "Gamma Stores", "GAMMA0003C"));
        await ExpectAsync(CreateAdminAsync(platform, companyId, AdminEmail), HttpStatusCode.Created);
        await SetPasswordByLinkAsync(AdminEmail, Phrase);
        await ApplyAsync(platform, companyId, "assign", planId);
        var trial = await CurrentAsync(platform, companyId);
        Assert.Equal("trial", Text(trial, "status"));
        Assert.Equal(CompanyStatus.Trial, (await CompanyRowAsync(companyId)).Status);
        var trialEnd = DateOnly.Parse(Text(trial, "endDate"), System.Globalization.CultureInfo.InvariantCulture);

        // The plan allows five staff; the sixth is refused with the limit and an upgrade hint.
        var admin = await SignedInAdminAsync();
        var roleId = Id(await ExpectAsync(
            admin.PostAsJsonAsync("/v1/roles", new { name = "Viewer", permissions = Permissions("staff:view") }), HttpStatusCode.Created));
        for (var i = 1; i <= 5; i++)
        {
            await ExpectAsync(CreateStaffAsync(admin, $"journey.staff{i}@example.test", roleId), HttpStatusCode.Created);
        }

        var refused = await ExpectAsync(CreateStaffAsync(admin, "journey.staff6@example.test", roleId), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(("plan-limit-reached", 5, 5), (Text(refused, "code"), refused.GetProperty("used").GetInt32(), refused.GetProperty("max").GetInt32()));
        Assert.Contains("Upgrade", Text(refused, "upgradeHint"), StringComparison.Ordinal);

        // The trial is expiring: reminder and invoice, each once however often the jobs run.
        SetDate(trialEnd.AddDays(-3));
        await RunAllJobsAsync();
        await RunAllJobsAsync();
        admin = await SignedInAdminAsync();
        Assert.Equal(1, await RemindersAsync(admin));
        var first = Assert.Single(await InvoiceRowsAsync(companyId));

        // Online payment: order, signed webhook, invoice paid, trial becomes an active subscription.
        var order = await OrderedAsync(admin, first.Id);
        await DeliveredAsync(Event("payment.captured", order, "pay_journey01"));
        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(companyId)).Status);
        platform = await AsAsync(SuperAdminId);
        var active = await CurrentAsync(platform, companyId);
        var paidEnd = DateOnly.Parse(Text(active, "endDate"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(("active", first.PeriodEnd), (Text(active, "status"), paidEnd));
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(companyId)).Status);

        // The paid period is expiring in its turn, and is not paid.
        SetDate(paidEnd.AddDays(-3));
        await RunAllJobsAsync();
        admin = await SignedInAdminAsync();
        Assert.Equal(2, await RemindersAsync(admin));
        var second = (await InvoiceRowsAsync(companyId))[^1];
        Assert.Equal((InvoiceStatus.Issued, paidEnd.AddDays(1)), (second.Status, second.PeriodStart));

        // Grace: the company is expired but its users still sign in and can start a payment.
        SetDate(paidEnd.AddDays(1));
        await RunAllJobsAsync();
        Assert.Equal(CompanyStatus.Expired, (await CompanyRowAsync(companyId)).Status);
        platform = await AsAsync(SuperAdminId);
        Assert.Equal("grace", Text(await CurrentAsync(platform, companyId), "status"));
        admin = await SignedInAdminAsync();
        var lateOrder = await OrderedAsync(admin, second.Id);

        // The grace days are over: suspended, sessions ended, sign-in refused.
        SetDate(paidEnd.AddDays(4));
        await RunAllJobsAsync();
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(companyId)).Status);
        await ExpectProblemAsync(LoginResponseAsync(AdminEmail), 403, "company-suspended");
        platform = await AsAsync(SuperAdminId);
        Assert.Equal("expired", Text(await CurrentAsync(platform, companyId), "status"));

        // The payment arrives late: it renews the subscription and lifts the suspension.
        await DeliveredAsync(Event("payment.captured", lateOrder, "pay_journey02"));
        Assert.All(await InvoiceRowsAsync(companyId), i => Assert.Equal(InvoiceStatus.Paid, i.Status));
        var renewed = await CurrentAsync(platform, companyId);
        Assert.Equal("active", Text(renewed, "status"));
        Assert.Equal(second.PeriodEnd.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Text(renewed, "endDate"));
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(companyId)).Status);
        admin = await SignedInAdminAsync();
        await ExpectAsync(admin.GetAsync("/v1/staff"), HttpStatusCode.OK);

        Assert.Equal(["assign", "payment", "grace", "expire", "payment"], (await EventRowsAsync(companyId)).Select(e => e.Action));
        Assert.All(await JobRunsAsync(), r => Assert.True(r.Succeeded, $"{r.Job}: {r.Error}"));
        // The other companies were left alone.
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Empty(await InvoiceRowsAsync(CompanyA));

        // The history names the company the entries belong to.
        var trail = await ExpectAsync(platform.GetAsync($"/v1/platform/audit-log?companyId={companyId}&pageSize=100&from=2026-11-01T00:00:00Z"), HttpStatusCode.OK);
        var entries = trail.GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(entries);
        Assert.All(entries, e => Assert.Equal("Gamma Stores", e.GetProperty("labels").GetProperty(companyId.ToString()).GetString()));
    }

    [Fact]
    public async Task Acceptance1_PlanEndingToday_IsSuspendedOnDayFour_AndItsUsersCannotSignIn()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Monthly", Cycle(graceDays: 3)), startDate: "2026-10-16");

        SetDay(4);
        await RunExpiryJobAsync();

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        await ExpectProblemAsync(LoginResponseAsync(EmailA), 403, "company-suspended");
    }

    [Fact]
    public async Task Acceptance2_TheSixthStaffUserOnAPlanOfFive_IsRefusedWithTheLimitAndAnUpgradeHint()
    {
        var platform = await AsAsync(SuperAdminId);
        await ApplyAsync(platform, CompanyA, "assign", await CreatePlanAsync(platform, "Five", Cycle(maxStaff: 5)));
        var roleId = await AddRoleAsync(CompanyA, "Viewer", "staff:view");
        var admin = await AsAsync(AshaId);
        for (var i = 1; i <= 5; i++)
        {
            await ExpectAsync(CreateStaffAsync(admin, $"limit.five{i}@example.test", roleId), HttpStatusCode.Created);
        }

        var problem = await ExpectAsync(CreateStaffAsync(admin, "limit.five6@example.test", roleId), HttpStatusCode.UnprocessableEntity);

        Assert.Equal(("plan-limit-reached", "staff", 5), (Text(problem, "code"), Text(problem, "limit"), problem.GetProperty("max").GetInt32()));
        Assert.Contains("Upgrade", Text(problem, "upgradeHint"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Acceptance3_ASignedWebhookForARenewal_MarksTheInvoicePaidAndExtendsTheSubscription()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);

        await DeliveredAsync(Event("payment.captured", orderId));

        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        var subscription = await SubscriptionOfAAsync();
        Assert.Equal((NextEnd, SubscriptionStatus.Active), (subscription.EndDate, subscription.Status));
    }

    [Fact]
    public async Task Acceptance4_AMaintenanceNotice_IsShownToEveryCompanyAdminAtSignInUntilDismissed()
    {
        var platform = await AsAsync(SuperAdminId);
        var noticeId = Id(await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/announcements", new { kind = "maintenance", title = "Maintenance", body = "Dummy text.", startsAt = "2026-11-01T00:00:00Z" }),
            HttpStatusCode.Created));

        foreach (var adminId in new[] { AshaId, ChitraId })
        {
            Assert.Equal([noticeId], await NoticesAsync(await AsAsync(adminId)));
        }

        var asha = Bearer((await SignInAsync(EmailA)).AccessToken);
        await ExpectAsync(asha.PostAsync($"/v1/announcements/{noticeId}/dismiss", null), HttpStatusCode.NoContent);

        Assert.Empty(await NoticesAsync(Bearer((await SignInAsync(EmailA)).AccessToken)));
        Assert.Equal([noticeId], await NoticesAsync(await AsAsync(ChitraId)));
    }

    private static async Task<List<Guid>> NoticesAsync(HttpClient client) =>
        [.. (await ExpectAsync(client.GetAsync("/v1/announcements/active"), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().Select(Id)];

    private static async Task<JsonElement> CurrentAsync(HttpClient platform, Guid companyId) =>
        (await ExpectAsync(platform.GetAsync(SubscriptionRoute(companyId)), HttpStatusCode.OK)).GetProperty("subscription");

    private static async Task<int> RemindersAsync(HttpClient admin) =>
        (await ExpectAsync(admin.GetAsync("/v1/notifications?pageSize=100"), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()
            .Count(n => Text(n, "type") == "subscription-expiring");

    private async Task<HttpClient> SignedInAdminAsync() => Bearer((await SignInAsync(AdminEmail)).AccessToken);

    /// <summary>15:30 company time on the date.</summary>
    private void SetDate(DateOnly date) => SetDay(date.DayNumber - Today.DayNumber);

    /// <summary>Every registered job, as the 15-minute scheduler runs them.</summary>
    private Task RunAllJobsAsync() => Factory.Services.GetRequiredService<JobRunner>().RunAllAsync(CancellationToken.None);
}
