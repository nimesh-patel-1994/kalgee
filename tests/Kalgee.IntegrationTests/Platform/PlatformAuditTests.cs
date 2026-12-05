using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>The Super Admin activity log (TS-011 step 7, AC REQ-004 #2).</summary>
[Trait("Batch", "WB-1.2.3")]
[Trait("Scenario", "BE-T-088")]
public sealed class PlatformAuditTests : CompanyTestBase
{
    private const string Log = "/v1/platform/audit-log";

    public PlatformAuditTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task ActionsInACompany_AreListedWithTimeAndUser_NewestFirst()
    {
        var platform = await AsAsync(SuperAdminId);
        var suspendedAt = Factory.Clock.UtcNow;
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        Advance(TimeSpan.FromMinutes(1));
        await ExpectAsync(StatusAsync(platform, CompanyA, "reactivate"), HttpStatusCode.OK);
        await ExpectAsync(StatusAsync(platform, CompanyB, "suspend"), HttpStatusCode.OK);
        Advance(TimeSpan.FromMinutes(1));
        var (actingAs, _) = await LoginAsAsync(platform, CompanyA);
        await ExpectAsync(
            actingAs.PostAsJsonAsync("/v1/roles", new { name = "Counter", permissions = Permissions("staff:view") }), HttpStatusCode.Created);
        // The company's own work is not a Super Admin action.
        var asha = await AsAsync(AshaId);
        await ExpectAsync(
            asha.PostAsJsonAsync("/v1/roles", new { name = "Packing", permissions = Permissions("staff:view") }), HttpStatusCode.Created);

        var entries = await EntriesAsync(platform, $"?companyId={CompanyA}&pageSize=100");

        Assert.All(entries, e =>
        {
            Assert.Equal(CompanyA, e.GetProperty("companyId").GetGuid());
            Assert.Equal("super_admin", e.GetProperty("actorRoleKind").GetString());
            Assert.Equal(SuperAdminId, e.GetProperty("actorUserId").GetGuid());
            Assert.Equal("Sam Super", e.GetProperty("actorName").GetString());
        });
        Assert.Equal(2, entries.Count(e => e.GetProperty("action").GetString() == "status-change"));
        Assert.Contains(entries, e => e.GetProperty("entityType").GetString() == "role" && e.GetProperty("viaImpersonation").GetBoolean());
        Assert.Single(entries, e => e.GetProperty("entityType").GetString() == "role" && e.GetProperty("action").GetString() == "create");
        var times = entries.Select(e => e.GetProperty("occurredAt").GetDateTimeOffset()).ToList();
        Assert.Equal(times.OrderByDescending(t => t), times);
        Assert.Equal(suspendedAt, times[^1], TimeSpan.FromMilliseconds(1));

        var everywhere = await EntriesAsync(platform, "?pageSize=100");
        Assert.Contains(everywhere, e => e.GetProperty("companyId").ValueKind == JsonValueKind.String && e.GetProperty("companyId").GetGuid() == CompanyB);
        Assert.All(everywhere, e => Assert.Equal("super_admin", e.GetProperty("actorRoleKind").GetString()));
    }

    [Fact]
    public async Task ActorAndDateRange_NarrowTheList()
    {
        var platform = await AsAsync(SuperAdminId);
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        var after = Factory.Clock.UtcNow.AddSeconds(30);
        Advance(TimeSpan.FromMinutes(1));
        await ExpectAsync(StatusAsync(platform, CompanyA, "reactivate"), HttpStatusCode.OK);

        Assert.NotEmpty(await EntriesAsync(platform, $"?actorUserId={SuperAdminId}"));
        Assert.Empty(await EntriesAsync(platform, $"?actorUserId={AshaId}"));
        var later = await EntriesAsync(platform, $"?companyId={CompanyA}&from={Uri.EscapeDataString(after.ToString("O"))}");
        var earlier = await EntriesAsync(platform, $"?companyId={CompanyA}&to={Uri.EscapeDataString(after.ToString("O"))}&from=2026-11-01T00:00:00Z");
        Assert.All(later, e => Assert.True(e.GetProperty("occurredAt").GetDateTimeOffset() >= after));
        Assert.All(earlier, e => Assert.True(e.GetProperty("occurredAt").GetDateTimeOffset() < after));
        Assert.NotEmpty(later);
        Assert.NotEmpty(earlier);

        // Without "from" only the last 30 days are read.
        Advance(TimeSpan.FromDays(31));
        Assert.Empty(await EntriesAsync(await AsAsync(SuperAdminId), $"?companyId={CompanyA}"));
    }

    [Fact]
    public async Task Log_IsForTheSuperAdminOnly_AndTheRangeIsBounded()
    {
        var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync((await AsAsync(AshaId)).GetAsync(Log), 403, "forbidden");
        var (actingAs, _) = await LoginAsAsync(platform, CompanyA);
        await ExpectProblemAsync(actingAs.GetAsync(Log), 403, "forbidden");
        await ExpectProblemAsync(platform.GetAsync($"{Log}?from=2025-01-01T00:00:00Z"), 400, "validation-failed");
        await ExpectProblemAsync(platform.GetAsync($"{Log}?pageSize=101"), 400, "validation-failed");
    }

    private static async Task<List<JsonElement>> EntriesAsync(HttpClient platform, string query) =>
        [.. (await ExpectAsync(platform.GetAsync(Log + query), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];
}
