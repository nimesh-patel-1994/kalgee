using Kalgee.Application.Common;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Persistence;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests
{
    private readonly PostgresFixture _postgres;

    public MigrationTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    [Trait("Scenario", "BE-T-002")]
    public async Task Migrate_EmptyDatabase_CreatesSnakeCaseSchemaWithoutPendingModelChanges()
    {
        var connectionString = PostgresFixture.AsOwner(await _postgres.CreateDatabaseAsync());
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString })
            .Build());
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<RequestContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<Kalgee.Infrastructure.Persistence.Interceptors.AuditColumnsInterceptor>();
        services.AddScoped<Kalgee.Infrastructure.Persistence.Interceptors.TenantGuardInterceptor>();
        services.AddScoped<Kalgee.Infrastructure.Persistence.Interceptors.AuditInterceptor>();
        services.AddDbContext<AppDbContext>(InfrastructureServiceCollectionExtensions.ConfigureDbContext);
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(db.Database.HasPendingModelChanges(), "The model has changes that no migration contains: add a migration.");
        await db.Database.MigrateAsync();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            select table_name, column_name from information_schema.columns
            where table_schema = 'public' and table_name <> '__EFMigrationsHistory'
            """;
        var columns = new List<(string Table, string Column)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        Assert.All(columns, c => Assert.Matches("^[a-z][a-z0-9_]*$", c.Column));
        var companies = columns.Where(c => c.Table == "companies").Select(c => c.Column).Order().ToList();
        Assert.Equal(
            [
                "address_line1", "address_line2", "city", "contact_email", "contact_phone", "created_at", "created_by", "currency",
                "deleted_at", "fy_start_month", "gstin", "id", "logo_file_id", "name", "pan", "permissions_version", "pincode",
                "purged_at", "state_code", "status", "timezone", "updated_at", "updated_by",
            ],
            companies);
        Assert.Contains(columns, c => c.Table == "company_status_history" && c.Column == "changed_by");
        Assert.Contains(columns, c => c.Table == "gst_states" && c.Column == "is_union_territory");
        // xmin is a PostgreSQL system column, so it is not listed here; the concurrency test proves it works.
        Assert.Contains(columns, c => c.Table == "idempotency_keys" && c.Column == "request_hash");
        Assert.Contains(columns, c => c.Table == "users" && c.Column == "password_hash");
        Assert.Contains(columns, c => c.Table == "users" && c.Column == "last_failed_login_at");
        Assert.DoesNotContain(columns, c => c.Table == "users" && c.Column == "password");
        Assert.Contains(columns, c => c.Table == "user_sessions" && c.Column == "previous_refresh_token_hash");
        Assert.Contains(columns, c => c.Table == "password_reset_tokens" && c.Column == "token_hash");

        await AssertIndexesAsync(connection);
        await AssertPaymentHistoryUsesItsIndexAsync(connection);

        // The new migration can be taken back (BE-REV-004).
        await db.GetService<IMigrator>().MigrateAsync("InitialCreate");
        await db.Database.MigrateAsync();
    }

    /// <summary>The order of <c>PaymentService.ListAsync</c> is read from the expression index, without a sort.</summary>
    private static async Task AssertPaymentHistoryUsesItsIndexAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            set enable_seqscan = off; set enable_bitmapscan = off;
            explain select * from subscription_payments where company_id = '00000000-0000-0000-0000-000000000001'
            order by coalesce(paid_at, created_at) desc, created_at desc, id desc limit 20
            """;
        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                plan.Add(reader.GetString(0));
            }
        }

        Assert.Contains(plan, line => line.Contains("ix_subscription_payments_company_history", StringComparison.Ordinal));
        Assert.DoesNotContain(plan, line => line.Contains("Sort", StringComparison.Ordinal));
        await using var reset = connection.CreateCommand();
        reset.CommandText = "reset enable_seqscan; reset enable_bitmapscan";
        await reset.ExecuteNonQueryAsync();
    }

    private static async Task AssertIndexesAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "select indexname from pg_indexes where schemaname = 'public'";
        var indexes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        string[] expected =
        [
            "ux_users_email", "ux_users_mobile", "ux_users_company_admin", "ix_users_company_kind_status_name",
            "ix_user_sessions_user_active", "ux_user_sessions_refresh_hash", "ix_user_sessions_previous_hash", "ux_user_sessions_push_token",
            "ux_password_reset_tokens_hash", "ix_password_reset_tokens_user_open",
            "ux_admin_roles_name", "ux_roles_company_name", "ix_user_roles_company_role", "ix_audit_log_company_occurred",
            "ix_audit_log_company_entity", "ix_audit_log_actor_occurred", "ix_files_company",
            "ux_companies_gstin", "ux_companies_pan", "ix_companies_status_name", "ix_company_status_history_company_changed",
            "ux_plans_name", "ux_plan_cycles_plan_cycle", "ux_subscriptions_company_current", "ix_subscriptions_status_end",
            "ix_subscriptions_company_created", "ix_subscription_events_company_occurred", "ix_job_runs_job_started",
            "ux_document_sequences", "ux_subscription_invoices_fy_number", "ux_subscription_invoices_period",
            "ix_subscription_invoices_company_issued", "ix_subscription_invoices_status_issued",
            "ix_subscription_payments_company_paid", "ix_subscription_payments_invoice",
            "ix_announcements_window", "ux_announcement_dismissals", "ux_global_categories_parent_name", "ix_audit_log_actor_kind_occurred",
            "ux_offboarding_open", "ix_offboarding_status_retention", "ix_subscription_payments_company_history",
        ];
        Assert.Subset(indexes.ToHashSet(), expected.ToHashSet());
    }
}
