using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Audit;
using Kalgee.Infrastructure.Persistence.Interceptors;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Access;

public sealed class AuditTests : AccessTestBase
{
    public AuditTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-051")]
    public async Task CreateThenEdit_ShowsWhoWhenAndTheOldAndNewValues()
    {
        var first = await AddRoleAsync(CompanyA, "First", "staff:view");
        var second = await AddRoleAsync(CompanyA, "Second", "audit:view");
        using var admin = await AsAsync(AshaId);
        var createdAt = Factory.Clock.UtcNow;
        var created = await ExpectAsync(CreateStaffAsync(admin, "edit.me@example.test", first), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        Advance(TimeSpan.FromMinutes(1));

        await ExpectAsync(
            admin.PatchAsJsonAsync($"/v1/staff/{id}", new { fullName = "Edited Name", roleIds = new[] { second }, version = created.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);

        var page = await ExpectAsync(admin.GetAsync($"/v1/audit-log?entityType=user&entityId={id}&actorUserId={AshaId}"), HttpStatusCode.OK);
        var entries = page.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["update", "create"], entries.Select(e => e.GetProperty("action").GetString()));
        Assert.All(entries, e =>
        {
            Assert.Equal(AshaId, e.GetProperty("actorUserId").GetGuid());
            Assert.Equal("Asha Admin", e.GetProperty("actorName").GetString());
            Assert.Equal("company_admin", e.GetProperty("actorRoleKind").GetString());
            Assert.Equal(CompanyA, e.GetProperty("companyId").GetGuid());
            Assert.False(e.GetProperty("viaImpersonation").GetBoolean());
        });
        Assert.Equal(createdAt, entries[1].GetProperty("occurredAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Equal(createdAt.AddMinutes(1), entries[0].GetProperty("occurredAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));

        var create = entries[1].GetProperty("changes");
        Assert.Equal(JsonValueKind.Null, create.GetProperty("fullName").GetProperty("old").ValueKind);
        Assert.Equal("Dev Staff", create.GetProperty("fullName").GetProperty("new").GetString());
        var update = entries[0].GetProperty("changes");
        Assert.Equal(["fullName", "roleIds"], update.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Dev Staff", update.GetProperty("fullName").GetProperty("old").GetString());
        Assert.Equal("Edited Name", update.GetProperty("fullName").GetProperty("new").GetString());
        Assert.Equal(first, update.GetProperty("roleIds").GetProperty("old")[0].GetGuid());
        Assert.Equal(second, update.GetProperty("roleIds").GetProperty("new")[0].GetGuid());
    }

    [Fact]
    [Trait("Scenario", "BE-T-051")]
    public async Task RoleCreateEditDelete_RecordsThePermissionLists()
    {
        using var admin = await AsAsync(AshaId);
        var role = await ExpectAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Trail", permissions = Permissions("staff:view") }), HttpStatusCode.Created);
        var id = role.GetProperty("id").GetGuid();
        Advance(TimeSpan.FromSeconds(1));
        await ExpectAsync(
            admin.PutAsJsonAsync($"/v1/roles/{id}", new { name = "Trail", permissions = Permissions("staff:view", "staff:edit"), version = role.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
        Advance(TimeSpan.FromSeconds(1));
        await ExpectAsync(admin.DeleteAsync($"/v1/roles/{id}"), HttpStatusCode.NoContent);

        var entries = (await AuditRowsAsync()).Where(a => a.EntityType == "role" && a.EntityId == id).ToList();

        Assert.Equal(["create", "update", "delete"], entries.Select(e => e.Action));
        var update = JsonElement.Parse(entries[1].Changes!);
        var permissions = Assert.Single(update.EnumerateObject());
        Assert.Equal("permissions", permissions.Name);
        Assert.Equal(["staff:view"], permissions.Value.GetProperty("old").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal(["staff:edit", "staff:view"], permissions.Value.GetProperty("new").EnumerateArray().Select(p => p.GetString()));
        var delete = JsonElement.Parse(entries[2].Changes!);
        Assert.Equal("Trail", delete.GetProperty("name").GetProperty("old").GetString());
        Assert.Equal(JsonValueKind.Null, delete.GetProperty("permissions").GetProperty("new").ValueKind);
    }

    [Fact]
    [Trait("Scenario", "BE-T-052")]
    public async Task PasswordAndTokenHashes_AreNeverShown()
    {
        var session = await SignInAsync(EmailA);
        var oldHash = (await UserRowAsync(AshaId)).PasswordHash!;
        using (var change = await SendAsAsync(session, HttpMethod.Post, "/v1/auth/change-password", ChangeBody(Phrase, NewPhrase)))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        var newHash = (await UserRowAsync(AshaId)).PasswordHash!;
        var rows = await AuditRowsAsync();

        var entry = Assert.Single(rows, a => a.EntityId == AshaId && a.Action == "update" && a.ActorUserId == AshaId);
        var hash = JsonElement.Parse(entry.Changes!).GetProperty("passwordHash");
        Assert.Equal(AuditInterceptor.Mask, hash.GetProperty("old").GetString());
        Assert.Equal(AuditInterceptor.Mask, hash.GetProperty("new").GetString());
        var all = string.Join('\n', rows.Select(r => r.Changes));
        Assert.DoesNotContain(oldHash, all, StringComparison.Ordinal);
        Assert.DoesNotContain(newHash, all, StringComparison.Ordinal);
        Assert.DoesNotContain("argon2", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tokenHash", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(NewPhrase, all, StringComparison.Ordinal);
        Assert.DoesNotContain(session.RefreshToken, all, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-030")]
    public async Task SecurityEvents_AreStoredInTheAuditTrail_WithoutSecrets()
    {
        var session = await SignInAsync(EmailA);
        (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        using (var logout = await SendAsAsync(session, HttpMethod.Post, "/v1/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        var rows = (await AuditRowsAsync()).Where(a => a.Action is "login" or "login-failed" or "logout").ToList();

        Assert.Equal(["login", "login-failed", "logout"], rows.Select(r => r.Action).Order());
        Assert.All(rows, r =>
        {
            Assert.Equal(AshaId, r.EntityId);
            Assert.Equal(CompanyA, r.CompanyId);
            Assert.False(string.IsNullOrEmpty(r.TraceId));
        });
        Assert.Equal(AshaId, rows.Single(r => r.Action == "login").ActorUserId);
        Assert.Equal(AuditActorKind.Anonymous, rows.Single(r => r.Action == "login-failed").ActorRoleKind);
        Assert.Equal(AuditActorKind.CompanyAdmin, rows.Single(r => r.Action == "logout").ActorRoleKind);
        var all = string.Join('\n', rows.Select(r => r.Changes));
        Assert.Contains("a***@e***.test", all, StringComparison.Ordinal);
        Assert.DoesNotContain(EmailA, all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("wrong-phrase-123", all, StringComparison.Ordinal);
        // The counters and timestamps a sign-in touches do not count as a change of the user.
        Assert.DoesNotContain(await AuditRowsAsync(), a => a.EntityId == AshaId && a.Action == "update" && a.ActorRoleKind == AuditActorKind.Anonymous);
    }

    [Fact]
    [Trait("Scenario", "BE-T-054")]
    public async Task Query_ShowsOnlyTheOwnCompany_AndBoundsTheDateRange()
    {
        using var other = await AsAsync(ChitraId);
        var foreign = await ExpectAsync(other.PostAsJsonAsync("/v1/roles", new { name = "Secret of B", permissions = Array.Empty<object>() }), HttpStatusCode.Created);
        using var admin = await AsAsync(AshaId);
        await ExpectAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Role of A", permissions = Array.Empty<object>() }), HttpStatusCode.Created);

        var page = await ExpectAsync(admin.GetAsync("/v1/audit-log?pageSize=100"), HttpStatusCode.OK);

        Assert.All(page.GetProperty("items").EnumerateArray(), e => Assert.Equal(CompanyA, e.GetProperty("companyId").GetGuid()));
        Assert.DoesNotContain("Secret of B", page.GetRawText(), StringComparison.Ordinal);
        var byId = await ExpectAsync(admin.GetAsync($"/v1/audit-log?entityId={foreign.GetProperty("id").GetGuid()}"), HttpStatusCode.OK);
        Assert.Equal(0, byId.GetProperty("totalCount").GetInt32());
        var byActor = await ExpectAsync(admin.GetAsync($"/v1/audit-log?actorUserId={ChitraId}"), HttpStatusCode.OK);
        Assert.Equal(0, byActor.GetProperty("totalCount").GetInt32());

        var to = Factory.Clock.UtcNow;
        var tooLong = $"/v1/audit-log?from={Uri.EscapeDataString(to.AddDays(-367).ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        await ExpectProblemAsync(admin.GetAsync(tooLong), 400, "validation-failed");
        var longest = $"/v1/audit-log?from={Uri.EscapeDataString(to.AddDays(-366).ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        await ExpectAsync(admin.GetAsync(longest), HttpStatusCode.OK);
        var old = $"/v1/audit-log?from={Uri.EscapeDataString(to.AddDays(-60).ToString("O"))}&to={Uri.EscapeDataString(to.AddDays(-40).ToString("O"))}";
        Assert.Equal(0, (await ExpectAsync(admin.GetAsync(old), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
    }

}

/// <summary>The trigger exists only in a migrated database.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuditTriggerTests
{
    private readonly PostgresFixture _postgres;

    public AuditTriggerTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    [Trait("Scenario", "BE-T-053")]
    public async Task UpdateDeleteAndTruncate_AreAlwaysRefused()
    {
        await using var factory = new ApiFactory(await _postgres.CreateDatabaseAsync(), withTestModel: false);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<Kalgee.Infrastructure.Persistence.AppDbContext>().Database.MigrateAsync();
        }

        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, """
            insert into audit_log (id, occurred_at, actor_role_kind, via_impersonation, entity_type, action)
            values (gen_random_uuid(), now(), 'system', false, 'user', 'create')
            """);

        foreach (var sql in new[] { "update audit_log set action = 'changed'", "delete from audit_log", "truncate audit_log" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql));
            Assert.Contains("append-only", refused.MessageText, StringComparison.Ordinal);
        }

        Assert.Equal("create", await ScalarAsync(connection, "select action from audit_log"));
        // A session variable is no way around the trigger.
        await ExecuteAsync(connection, "set kalgee.purge = 'on'");
        var bypass = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, "delete from audit_log"));
        Assert.Contains("append-only", bypass.MessageText, StringComparison.Ordinal);
        Assert.Equal(1L, await ScalarAsync(connection, "select count(*) from audit_log"));
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
}
