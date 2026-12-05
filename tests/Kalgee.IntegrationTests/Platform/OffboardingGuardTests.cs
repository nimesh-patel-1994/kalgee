using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Notifications;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>
/// A company with an open offboarding request gets no new invoices or changes; money that arrives for an open invoice is still
/// booked, and nothing is booked as paid for a deleted or purged company (TS-011 step 8, AC WB-1.2.3 #4).
/// </summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class OffboardingGuardTests : OnlinePaymentTestBase
{
    public OffboardingGuardTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "BE-T-089")]
    [InlineData("subscription-assign")]
    [InlineData("subscription-upgrade")]
    [InlineData("subscription-renew")]
    [InlineData("invoice-issue")]
    [InlineData("company-update")]
    [InlineData("company-delete")]
    [InlineData("admin-create")]
    [InlineData("admin-update")]
    [InlineData("admin-reset")]
    [InlineData("login-as")]
    public async Task AChangeDuringOffboarding_IsRefused(string route)
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        var planId = await CreatePlanAsync(platform, "Other plan", Cycle(price: 2000));
        await OffboardAsync(platform);
        var company = await GetCompanyAsync(platform, CompanyA);
        var version = company.GetProperty("version").GetInt64();
        var companyRoute = $"{Platform}/{CompanyA}";
        var actions = $"{companyRoute}/subscription/actions";

        var request = route switch
        {
            "subscription-assign" => platform.PostAsJsonAsync(actions, new { action = "assign", reason = "Test", planId, cycle = "monthly" }),
            "subscription-upgrade" => platform.PostAsJsonAsync(actions, new { action = "upgrade", reason = "Test", planId }),
            "subscription-renew" => platform.PostAsJsonAsync(actions, new { action = "renew", reason = "Test" }),
            "invoice-issue" => IssueAsync(platform, CompanyA, NextDay),
            "company-update" => platform.PatchAsJsonAsync(companyRoute, new { version, contactPhone = "+919811111111" }),
            "company-delete" => platform.DeleteAsync(companyRoute),
            "admin-create" => CreateAdminAsync(platform, CompanyA, "nila.admin@example.test"),
            "admin-update" => platform.PatchAsJsonAsync($"{companyRoute}/admin", new { version = 1, fullName = "Changed Name" }),
            "admin-reset" => platform.PostAsync($"{companyRoute}/admin/reset-credentials", null),
            "login-as" => platform.PostAsJsonAsync($"{companyRoute}/impersonation", new { reason = "Support" }),
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };

        await ExpectProblemAsync(request, 422, "offboarding-open");
        Assert.Empty(await InvoiceRowsAsync(CompanyA));
        Assert.Equal(version, (await GetCompanyAsync(platform, CompanyA)).GetProperty("version").GetInt64());
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task TheRenewalInvoiceJob_LeavesACompanyBeingOffboardedOut()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        await SubscribeAsync(platform, CompanyB);
        await OffboardAsync(platform);
        // Five days before the end date.
        SetDay(24);

        await RunRenewalInvoiceJobAsync();

        Assert.Empty(await InvoiceRowsAsync(CompanyA));
        Assert.Single(await InvoiceRowsAsync(CompanyB));
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task TheReminderJob_LeavesACompanyBeingOffboardedOut()
    {
        var platform = await AsAsync(SuperAdminId);
        await SubscribeAsync(platform, CompanyA);
        await SubscribeAsync(platform, CompanyB);
        await OffboardAsync(platform);
        // Seven days before the end date.
        SetDay(22);

        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(SubscriptionReminderJob.JobName, CancellationToken.None));

        var reminded = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().Notifications.IgnoreQueryFilters()
            .Select(n => n.CompanyId).Distinct().ToListAsync());
        Assert.Equal([CompanyB], reminded);
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task TheExpiryJob_LeavesACompanyBeingOffboardedOut_UntilTheRequestIsCancelled()
    {
        var platform = await AsAsync(SuperAdminId);
        await SubscribeAsync(platform, CompanyA);
        await SubscribeAsync(platform, CompanyB);
        var requestId = await OffboardAsync(platform);
        var status = (await SubscriptionOfAAsync()).Status;
        var events = (await EventRowsAsync(CompanyA)).Count;
        // Past the end date and any grace days.
        SetDay(90);

        await RunExpiryJobAsync();

        Assert.Equal(status, (await SubscriptionOfAAsync()).Status);
        Assert.Equal(events, (await EventRowsAsync(CompanyA)).Count);
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyB)).Status);

        var later = await AsAsync(SuperAdminId);
        await ExpectAsync(later.PostAsync($"/v1/platform/offboarding-requests/{requestId}/cancel", null), HttpStatusCode.OK);
        await RunExpiryJobAsync();

        Assert.Equal(SubscriptionStatus.Expired, (await SubscriptionOfAAsync()).Status);
    }

    [Theory]
    [Trait("Scenario", "BE-T-132")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APaymentDuringOffboarding_IsBooked_AndTheSuspensionStays(bool online)
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        await OffboardAsync(platform);

        if (online)
        {
            await DeliveredAsync(Event("payment.captured", orderId));
        }
        else
        {
            await ExpectAsync(PayByHandAsync(platform, invoiceId), HttpStatusCode.Created);
        }

        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        Assert.Equal(NextEnd, (await SubscriptionOfAAsync()).EndDate);
        Assert.Equal("suspended", Text(await GetCompanyAsync(platform, CompanyA), "status"));
    }

    [Theory]
    [Trait("Scenario", "BE-T-132")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACaptureForADeletedOrPurgedCompany_IsExcess_AndTheInvoiceStaysUnpaid(bool purged)
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        if (purged)
        {
            await OffboardAsync(platform);
            await RunAsync(OffboardingExportJobName);
            SetDay(31);
            await RunAsync(OffboardingDeletionJobName);
            Assert.True((await CompanyRowAsync(CompanyA)).PurgedAt is not null);
        }
        else
        {
            await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);
        }

        await DeliveredAsync(Event("payment.captured", orderId));

        Assert.Equal(PaymentStatus.Excess, Assert.Single(await PaymentRowsAsync()).Status);
        Assert.Equal(WebhookOutcome.Excess, Assert.Single(await WebhookRowsAsync()).Outcome);
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        var later = await AsAsync(SuperAdminId);
        await ExpectProblemAsync(PayByHandAsync(later, invoiceId), 404, "not-found");
        await ExpectProblemAsync(later.PostAsJsonAsync($"{Platform}/{CompanyA}/impersonation", new { reason = "Support" }), 404, "not-found");
    }

    private const string OffboardingExportJobName = Application.Platform.Offboarding.OffboardingExportJob.JobName;

    private const string OffboardingDeletionJobName = Application.Platform.Offboarding.OffboardingDeletionJob.JobName;

    private static async Task<string> OffboardAsync(HttpClient platform)
    {
        var name = Text(await GetCompanyAsync(platform, CompanyA), "name");
        var request = await ExpectAsync(
            platform.PostAsJsonAsync($"{Platform}/{CompanyA}/offboarding", new { confirmName = name, reason = "Leaving", retentionDays = 30 }),
            HttpStatusCode.Created);
        return Text(request, "id");
    }

    private static async Task<HttpResponseMessage> PayByHandAsync(HttpClient platform, Guid invoiceId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { method = "cash", reference = "TEST-REF-1", paidOn = "2026-11-15", amount = 1180 }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await platform.SendAsync(request);
    }

    private async Task RunAsync(string job) =>
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(job, CancellationToken.None));
}
