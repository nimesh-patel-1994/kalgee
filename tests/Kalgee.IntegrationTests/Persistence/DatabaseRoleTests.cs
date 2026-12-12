using System.Net;

using Kalgee.Infrastructure.Persistence;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Persistence;

/// <summary>The rights of the application and purge roles on a migrated database (SEC-BE-009, AC WB-1.2.1 #3).</summary>
[Collection(PostgresCollection.Name)]
[Trait("Batch", "WB-1.2.1")]
[Trait("Scenario", "BE-T-123")]
public sealed class DatabaseRoleTests
{
    private const string InsertAuditRow = """
        insert into audit_log (id, occurred_at, actor_role_kind, via_impersonation, entity_type, action)
        values (gen_random_uuid(), now(), 'system', false, 'user', 'create')
        """;

    private readonly PostgresFixture _postgres;

    public DatabaseRoleTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Theory]
    [InlineData("create table intruder (id int)")]
    [InlineData("create schema intruder")]
    [InlineData("alter table users add column intruder int")]
    [InlineData("drop table audit_log")]
    [InlineData("update audit_log set action = 'changed'")]
    [InlineData("delete from audit_log")]
    [InlineData("update stock_movements set id = id")]
    [InlineData("delete from stock_movements")]
    [InlineData("truncate stock_movements")]
    [InlineData("update price_history set id = id")]
    [InlineData("delete from price_history")]
    [InlineData("truncate price_history")]
    [InlineData("truncate audit_log")]
    [InlineData("delete from subscription_invoices")]
    [InlineData("delete from subscription_payments")]
    [InlineData("delete from document_sequences")]
    [InlineData("delete from secret_values")]
    [InlineData("delete from webhook_events")]
    [InlineData("update webhook_events set outcome = 'ignored'")]
    [InlineData("delete from announcements")]
    [InlineData("delete from announcement_dismissals")]
    [InlineData("update announcement_dismissals set dismissed_at = now()")]
    [InlineData("delete from compliance_profiles")]
    [InlineData("update compliance_profiles set name = 'x'")]
    [InlineData("insert into compliance_profiles (code, name, fields) values ('other', 'x', '[]')")]
    [InlineData("truncate users cascade")]
    [InlineData("alter table audit_log disable trigger all")]
    [InlineData("set session_replication_role = replica")]
    [InlineData("set role kalgee")]
    [InlineData("""select * from "__EFMigrationsHistory" """)]
    [InlineData("""delete from "__EFMigrationsHistory" """)]
    public async Task ApplicationRole_SchemaAndHistoryChanges_AreRefusedByTheDatabase(string sql)
    {
        await using var connection = await OpenAsync(await MigratedAsync());
        await ExecuteAsync(connection, InsertAuditRow);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Equal("create", await ScalarAsync(connection, "select action from audit_log"));
    }

    [Fact]
    public async Task ApplicationRole_NormalReadsAndWrites_Work()
    {
        var connectionString = await MigratedAsync();
        await using var connection = await OpenAsync(connectionString);

        Assert.Equal(1, await ExecuteAsync(connection, InsertAuditRow));
        Assert.Equal(1L, await ScalarAsync(connection, "select count(*) from audit_log"));
        Assert.True((long)(await ScalarAsync(connection, "select count(*) from gst_states"))! > 0);
        await ExecuteAsync(connection, """
            insert into idempotency_keys (id, user_id, key, method, route, request_hash, status, created_at, expires_at)
            select gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'POST', '/v1/x', '\x01', 'in_progress', now(), now()
            """);
        Assert.Equal(1, await ExecuteAsync(connection, "update idempotency_keys set route = '/v1/y'"));
        Assert.Equal(1, await ExecuteAsync(connection, "delete from idempotency_keys"));
    }

    [Fact]
    public async Task ApplicationRole_ATableAndSequenceAddedByALaterMigration_AreUsableButNotOwned()
    {
        var connectionString = await MigratedAsync();
        await using var owner = await OpenAsync(PostgresFixture.AsOwner(connectionString));
        await ExecuteAsync(owner, "create table later_table (id serial primary key, name text)");
        await using var connection = await OpenAsync(connectionString);

        Assert.Equal(1, await ExecuteAsync(connection, "insert into later_table (name) values ('a')"));
        Assert.Equal(1, await ExecuteAsync(connection, "delete from later_table"));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, "drop table later_table"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task Roles_HaveNoServerRightsAndAreNotMembersOfTheOwner()
    {
        await using var connection = await OpenAsync(await _postgres.CreateDatabaseAsync());

        Assert.Equal(2L, await ScalarAsync(connection, """
            select count(*) from pg_roles
            where rolname in ('kalgee_app', 'kalgee_purge') and rolcanlogin
              and not (rolsuper or rolcreatedb or rolcreaterole or rolbypassrls or rolreplication)
              and not pg_has_role(oid, 'kalgee', 'MEMBER')
            """));
    }

    [Fact]
    public async Task PurgeRole_MayOnlyReadAndDeleteTheTenantTables()
    {
        var connectionString = await MigratedAsync();
        await using var owner = await OpenAsync(PostgresFixture.AsOwner(connectionString));

        // Every table with a company_id, and no other: a migration that adds a tenant table has to grant it. Invoices and payments
        // are kept (TS-011 step 8), so they are read only.
        // secret_values holds the company secrets by scope instead of a company_id.
        var expected = await ScalarAsync(owner, """
            select string_agg(table_name || ':' || right_name, ',' order by table_name, right_name)
            from information_schema.columns, unnest(array['DELETE', 'SELECT']) as right_name
            where table_schema = 'public' and (column_name = 'company_id' or (table_name = 'companies' and column_name = 'id' and right_name = 'SELECT')
                or (table_name = 'secret_values' and column_name = 'scope'))
              and not (right_name = 'DELETE' and table_name in ('subscription_invoices', 'subscription_payments', 'offboarding_requests'))
            """);
        var granted = await ScalarAsync(owner, """
            select string_agg(c.relname || ':' || a.privilege_type, ',' order by c.relname, a.privilege_type)
            from pg_class c, aclexplode(c.relacl) a
            where c.relnamespace = 'public'::regnamespace and a.grantee = 'kalgee_purge'::regrole
            """);
        Assert.Equal(expected, granted);

        await using var purge = await OpenAsync(PostgresFixture.AsPurge(connectionString));
        await ExecuteAsync(purge, "delete from user_sessions");
        foreach (var sql in new[] { "select * from gst_states", "delete from subscription_invoices", "delete from subscription_payments", "update users set full_name = 'x'", InsertAuditRow, "create table intruder (id int)" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(purge, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    public async Task Migration_OnADatabaseThatAlreadyHoldsData_GrantsTheExistingTablesAndCanBeTakenBack()
    {
        var connectionString = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(connectionString, "CompanyManagement");
        await using var connection = await OpenAsync(connectionString);
        var before = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, InsertAuditRow));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, before.SqlState);

        await PostgresFixture.MigrateAsOwnerAsync(connectionString);
        Assert.Equal(1, await ExecuteAsync(connection, InsertAuditRow));

        await PostgresFixture.MigrateAsOwnerAsync(connectionString, "CompanyManagement");
        var after = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, InsertAuditRow));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, after.SqlState);
    }

    [Fact]
    public async Task RolesScript_RunAgain_Succeeds()
    {
        var (exitCode, error) = await _postgres.RerunRolesScriptAsync();

        Assert.True(exitCode == 0, error);
    }

    [Theory]
    [InlineData(PostgresFixture.AppRole, "alter role kalgee_app createdb", "alter role kalgee_app nocreatedb")]
    [InlineData(PostgresFixture.PurgeRole, "alter role kalgee_purge replication", "alter role kalgee_purge noreplication")]
    [InlineData(PostgresFixture.PurgeRole, "grant pg_write_all_data to kalgee_purge", "revoke pg_write_all_data from kalgee_purge")]
    public async Task RolesScript_WithAnUnsafeRole_FailsAndEnablesNothing(string role, string spoil, string restore)
    {
        // The roles belong to the cluster: the tests of this collection run one at a time, and the finally block puts them back.
        const string State = """
            select string_agg(rolname || ':' || rolcanlogin || ':' || rolpassword, ',' order by rolname)
            from pg_authid where rolname in ('kalgee_app', 'kalgee_purge')
            """;
        await using var owner = await OpenAsync(PostgresFixture.AsOwner(await _postgres.CreateDatabaseAsync()));
        try
        {
            await ExecuteAsync(owner, $"alter role kalgee_app nologin; alter role kalgee_purge nologin; {spoil}");
            var before = await ScalarAsync(owner, State);

            var (exitCode, error) = await _postgres.RunRolesScriptAsync("another-app-value", "another-purge-value"); // secret-scan:ignore (dummy)

            Assert.NotEqual(0, exitCode);
            Assert.Contains($"role {role} must not be", error, StringComparison.Ordinal);
            Assert.Equal(before, await ScalarAsync(owner, State));
        }
        finally
        {
            await ExecuteAsync(owner, restore);
            var (exitCode, error) = await _postgres.RerunRolesScriptAsync();
            Assert.True(exitCode == 0, error);
        }
    }

    [Theory]
    [InlineData(null, "kalgee_app")]
    [InlineData("", "kalgee_app")]
    public async Task RolesScript_WithoutAPassword_FailsNamingTheRole(string? appPassword, string role)
    {
        // The purge password is never reached, so the passwords of the run stay as they are.
        var (exitCode, error) = await _postgres.RunRolesScriptAsync(appPassword, "unused");

        Assert.NotEqual(0, exitCode);
        Assert.Contains($"password for role {role} is not set", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RolesScript_WithoutThePurgePassword_FailsNamingTheRole()
    {
        var (exitCode, error) = await _postgres.RunRolesScriptAsync("unused", null);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("password for role kalgee_purge is not set", error, StringComparison.Ordinal);
    }

    private async Task<string> MigratedAsync()
    {
        var connectionString = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(connectionString);
        return connectionString;
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
}

/// <summary>The API refuses a database role with more than data rights (SEC-BE-009).</summary>
[Collection(PostgresCollection.Name)]
[Trait("Batch", "WB-1.2.1")]
[Trait("Scenario", "BE-T-124")]
public sealed class DatabaseRoleGuardTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=3;Pooling=false";

    private readonly PostgresFixture _postgres;

    public DatabaseRoleGuardTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Start_WithTheApplicationConnection_Starts()
    {
        var connectionString = await MigratedAsync();
        await using var factory = new ApiFactory(connectionString, withTestModel: false);
        using var client = factory.CreateClient();

        using var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        using var scope = factory.Services.CreateScope();
        var role = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database
            .SqlQueryRaw<string>("select current_user::text as \"Value\"").ToListAsync();
        Assert.Equal([PostgresFixture.AppRole], role);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task Start_WithTheOwnerConnection_RefusesWithAClearMessage(string environment)
    {
        var owner = PostgresFixture.AsOwner(await MigratedAsync());

        await AssertRefusedAsync(owner, "is a superuser", environment);
    }

    [Theory]
    [InlineData("alter table gst_states owner to {0}", "owns application tables")]
    [InlineData("grant kalgee_table_owner to {0}", "owns application tables")]
    [InlineData("grant create on schema public to {0}", "may create objects in the schema")]
    [InlineData("grant pg_write_all_data to {0}", "is a member of another role")]
    [InlineData("alter role {0} createrole", "may create roles or databases")]
    [InlineData("alter role {0} createdb", "may create roles or databases")]
    [InlineData("alter role {0} bypassrls", "may create roles or databases")]
    [InlineData("alter role {0} replication", "may create roles or databases")]
    [InlineData("do $$ begin execute format('grant create on database %I to {0}', current_database()); end $$", "may create schemas in the database")]
    public async Task Start_WithARoleThatIsNotASuperuserButHasTooMuch_Refuses(string grant, string reason)
    {
        var connectionString = await MigratedAsync();
        var role = "kalgee_test_" + Guid.NewGuid().ToString("N");
        var password = Guid.NewGuid().ToString("N"); // secret-scan:ignore (variable)
        await using (var owner = new NpgsqlConnection(PostgresFixture.AsOwner(connectionString)))
        {
            await owner.OpenAsync();
            // The shared table owner is a role of the cluster, so it is created only once.
            await using var command = new NpgsqlCommand(
                $"""
                do $$ begin
                    if not exists (select 1 from pg_roles where rolname = 'kalgee_table_owner') then create role kalgee_table_owner; end if;
                end $$;
                alter table modules owner to kalgee_table_owner;
                create role {role} login password '{password}';
                {string.Format(System.Globalization.CultureInfo.InvariantCulture, grant, role)};
                """,
                owner);
            await command.ExecuteNonQueryAsync();
        }

        var limited = new NpgsqlConnectionStringBuilder(connectionString) { Username = role, Password = password }.ToString(); // secret-scan:ignore (variable)

        await AssertRefusedAsync(limited, reason);
    }

    [Fact]
    public async Task Start_OwnerThatOnlySwitchedToTheApplicationRole_Refuses()
    {
        var switched = new NpgsqlConnectionStringBuilder(PostgresFixture.AsOwner(await MigratedAsync())) { Options = "-c role=kalgee_app" }.ToString();

        await AssertRefusedAsync(switched, "was switched to from another role");
    }

    [Fact]
    public async Task Start_WithAWrongPassword_RefusesNamingTheRole()
    {
        var wrong = new NpgsqlConnectionStringBuilder(await MigratedAsync()) { Password = Guid.NewGuid().ToString("N") }.ToString(); // secret-scan:ignore (random)

        await AssertRefusedAsync(wrong, $"as role '{PostgresFixture.AppRole}' (error 28P01)");
    }

    [Fact]
    public async Task DatabaseUnreachableAtStart_TheRoleIsCheckedOnTheFirstConnection()
    {
        var connectionString = await MigratedAsync();
        await using var factory = new ApiFactory(Unreachable, withTestModel: false);
        using var client = factory.CreateClient();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();

        configuration["ConnectionStrings:Default"] = PostgresFixture.AsOwner(connectionString);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.IgnoreQueryFilters();
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => users.CountAsync());
            Assert.Contains("is a superuser", refused.Message, StringComparison.Ordinal);
        }

        configuration["ConnectionStrings:Default"] = connectionString;
        using var allowed = factory.Services.CreateScope();
        Assert.Equal(0, await allowed.ServiceProvider.GetRequiredService<AppDbContext>().Users.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task AVerifiedConnectionString_DoesNotVouchForAnother()
    {
        var connectionString = await MigratedAsync();
        await using var factory = new ApiFactory(connectionString, withTestModel: false);
        using var client = factory.CreateClient();
        var configuration = factory.Services.GetRequiredService<IConfiguration>();

        configuration["ConnectionStrings:Default"] = PostgresFixture.AsOwner(connectionString);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.IgnoreQueryFilters();
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => users.CountAsync());

        Assert.Contains("is a superuser", refused.Message, StringComparison.Ordinal);
    }

    private static async Task AssertRefusedAsync(string connectionString, string reason, string environment = "Development")
    {
        await using var factory = new ApiFactory(connectionString, environment, withTestModel: false);

        var refused = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("The API refuses to start", refused.Message, StringComparison.Ordinal);
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
        var logged = Assert.Single(factory.Logs.Entries, e => e.StartsWith("The API refuses to start", StringComparison.Ordinal));
        Assert.Contains(reason, logged, StringComparison.Ordinal);
        var password = new NpgsqlConnectionStringBuilder(connectionString).Password!; // secret-scan:ignore (variable)
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Contains(password, StringComparison.Ordinal));
        Assert.DoesNotContain(password, refused.ToString(), StringComparison.Ordinal);
    }

    private async Task<string> MigratedAsync()
    {
        var connectionString = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(connectionString);
        return connectionString;
    }
}
