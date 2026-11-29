using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Billing;
using Kalgee.Domain.Billing;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Billing settings and invoices as the Super Admin uses them. Every number is made-up test data.</summary>
public abstract class BillingTestBase : SubscriptionTestBase
{
    protected const string Settings = "/v1/platform/settings";
    protected const string Invoices = "/v1/platform/subscription-invoices";

    protected BillingTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>The test companies are in state 24.</summary>
    protected static object Billing(string stateCode = "24") => new
    {
        legalName = "Test Platform Private Limited",
        gstin = TestCompanies.Gstin(stateCode, "TESTP0000T"),
        address = "1 Dummy Street, Sample City",
        sac = "999999",
        taxRate = 18,
        invoicePrefix = "KLG",
    };

    protected static async Task<JsonElement> SaveBillingAsync(HttpClient platform, string stateCode = "24")
    {
        var current = await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK);
        return await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new { billing = Billing(stateCode), version = current.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
    }

    /// <summary>A new monthly subscription of the company with the price.</summary>
    protected static async Task<JsonElement> SubscribeAsync(HttpClient platform, Guid companyId, decimal price = 1000, string? startDate = null, int graceDays = 3) =>
        await ApplyAsync(
            platform, companyId, "assign",
            await CreatePlanAsync(platform, $"Plan {Guid.NewGuid():N}", Cycle(price: price, graceDays: graceDays)),
            startDate: startDate);

    protected static Task<HttpResponseMessage> IssueAsync(HttpClient platform, Guid companyId, string periodStart) =>
        platform.PostAsJsonAsync(Invoices, new { companyId, periodStart });

    protected static Task<JsonElement> IssuedAsync(HttpClient platform, Guid companyId, string periodStart) =>
        ExpectAsync(IssueAsync(platform, companyId, periodStart), HttpStatusCode.Created);

    protected static decimal Money(JsonElement element, string property) => element.GetProperty(property).GetDecimal();

    protected Task<List<SubscriptionInvoice>> InvoiceRowsAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().SubscriptionInvoices.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.CompanyId == companyId).OrderBy(i => i.PeriodStart).ToListAsync());

    protected async Task RunRenewalInvoiceJobAsync()
    {
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(RenewalInvoiceJob.JobName, CancellationToken.None));
        Assert.True((await JobRunsAsync())[^1].Succeeded);
    }
}
