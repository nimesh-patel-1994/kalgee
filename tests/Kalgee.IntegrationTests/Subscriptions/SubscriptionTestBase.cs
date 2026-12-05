using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Subscriptions;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Plans and subscriptions as the Super Admin uses them. The clock starts on 2026-11-15, 15:30 in the companies' timezone.</summary>
public abstract class SubscriptionTestBase : CompanyTestBase
{
    protected const string Plans = "/v1/platform/plans";

    protected static readonly DateOnly Today = new(2026, 11, 15);

    protected SubscriptionTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected static object Cycle(
        string cycle = "monthly", decimal price = 499, int trialDays = 0, int graceDays = 3, int? maxStaff = 5, bool ecommerce = false, params string[] modules) => new
        {
            cycle,
            price,
            trialDays,
            graceDays,
            maxStaff,
            maxProducts = 100,
            ecommerce,
            modules = modules.Length == 0 ? ["products"] : modules,
        };

    protected static object PlanBody(string name, params object[] cycles) =>
        new { name, planType = "inventory", cycles = cycles.Length == 0 ? [Cycle()] : cycles };

    protected static async Task<Guid> CreatePlanAsync(HttpClient platform, string name, params object[] cycles) =>
        (await ExpectAsync(platform.PostAsJsonAsync(Plans, PlanBody(name, cycles)), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    protected static string SubscriptionRoute(Guid companyId) => $"{Platform}/{companyId}/subscription";

    protected static Task<HttpResponseMessage> ActAsync(HttpClient platform, Guid companyId, object body) =>
        platform.PostAsJsonAsync($"{SubscriptionRoute(companyId)}/actions", body);

    /// <summary>The subscription after an action that succeeds.</summary>
    protected static async Task<JsonElement> ApplyAsync(HttpClient platform, Guid companyId, string action, Guid? planId = null, string? cycle = null, string? startDate = null) =>
        (await ExpectAsync(
            ActAsync(platform, companyId, new Dictionary<string, object?>
            {
                ["action"] = action,
                ["reason"] = $"Support request: {action}",
                ["planId"] = planId,
                ["cycle"] = cycle ?? (action == "assign" ? "monthly" : null),
                ["startDate"] = startDate,
            }.Where(p => p.Value is not null).ToDictionary()),
            HttpStatusCode.OK)).GetProperty("subscription");

    protected static async Task<List<JsonElement>> EventsAsync(HttpClient platform, Guid companyId) =>
        [.. (await ExpectAsync(platform.GetAsync($"{SubscriptionRoute(companyId)}/events?pageSize=100"), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];

    protected static string Text(JsonElement element, string property) => element.GetProperty(property).GetString()!;

    /// <summary>Moves the clock to 15:30 company time, so many days after <see cref="Today"/>.</summary>
    protected void SetDay(int daysAfterToday) =>
        Factory.Clock.UtcNow = new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero).AddDays(daysAfterToday);

    /// <summary>The runner records a failed run and still returns true, so a failed run is asserted here and shows its error.</summary>
    protected async Task RunExpiryJobAsync(bool expectSuccess = true)
    {
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(SubscriptionExpiryJob.JobName, CancellationToken.None));
        if (expectSuccess)
        {
            Assert.Empty((await JobRunsAsync()).Where(r => !r.Succeeded).Select(r => $"{r.Job}: {r.Error}"));
        }
    }

    protected Task<List<JobRun>> JobRunsAsync() => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().JobRuns.AsNoTracking().OrderBy(r => r.StartedAt).ThenBy(r => r.Id).ToListAsync());

    protected Task<List<SubscriptionEvent>> EventRowsAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().SubscriptionEvents.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.CompanyId == companyId).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).ToListAsync());
}
