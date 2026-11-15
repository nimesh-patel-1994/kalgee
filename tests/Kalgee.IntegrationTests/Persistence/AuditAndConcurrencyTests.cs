using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.IntegrationTests.Persistence;

public sealed class AuditAndConcurrencyTests : ApiTestBase
{
    public AuditAndConcurrencyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-003")]
    public async Task Create_ClientSendsCreatedAt_ServerStampsFromClockAndUser()
    {
        using var client = ClientFor(UserA, CompanyA);

        var created = await client.PostAsJsonAsync("/v1/test-widgets", new { name = "w1", createdAt = "1999-01-01T00:00:00Z", createdBy = Guid.Empty });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        await using var db = Factory.CreateDbContext(CompanyA);
        var widget = await db.Widgets.AsNoTracking().SingleAsync(w => w.Id == id);
        Assert.Equal(Factory.Clock.UtcNow, widget.CreatedAt);
        Assert.Equal(Factory.Clock.UtcNow, widget.UpdatedAt);
        Assert.Equal(UserA, widget.CreatedBy);
        Assert.Equal(CompanyA, widget.CompanyId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-003")]
    public async Task Update_LaterSave_ChangesUpdatedStampOnly()
    {
        using var client = ClientFor(UserA, CompanyA);
        var created = await ReadJsonAsync(await client.PostAsJsonAsync("/v1/test-widgets", new { name = "w1" }));
        var createdAt = Factory.Clock.UtcNow;
        Factory.Clock.UtcNow = createdAt.AddHours(2);
        using var other = ClientFor(UserA2, CompanyA);

        var updated = await other.PatchAsJsonAsync($"/v1/test-widgets/{created.GetProperty("id").GetGuid()}", new { name = "w2", version = created.GetProperty("version").GetInt64() });

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        await using var db = Factory.CreateDbContext(CompanyA);
        var widget = await db.Widgets.AsNoTracking().SingleAsync();
        Assert.Equal(createdAt, widget.CreatedAt);
        Assert.Equal(UserA, widget.CreatedBy);
        Assert.Equal(createdAt.AddHours(2), widget.UpdatedAt);
        Assert.Equal(UserA2, widget.UpdatedBy);
    }

    [Fact]
    [Trait("Scenario", "BE-T-004")]
    public async Task Patch_StaleVersion_Returns409ConflictVersionAndKeepsRow()
    {
        using var client = ClientFor(UserA, CompanyA);
        var created = await ReadJsonAsync(await client.PostAsJsonAsync("/v1/test-widgets", new { name = "original" }));
        var id = created.GetProperty("id").GetGuid();
        var v1 = created.GetProperty("version").GetInt64();

        var first = await client.PatchAsJsonAsync($"/v1/test-widgets/{id}", new { name = "first edit", version = v1 });
        var stale = await client.PatchAsJsonAsync($"/v1/test-widgets/{id}", new { name = "stale edit", version = v1 });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotEqual(v1, (await ReadJsonAsync(first)).GetProperty("version").GetInt64());
        await AssertProblemAsync(stale, 409, "conflict-version");
        await using var db = Factory.CreateDbContext(CompanyA);
        Assert.Equal("first edit", (await db.Widgets.AsNoTracking().SingleAsync(w => w.Id == id)).Name);
    }
}
