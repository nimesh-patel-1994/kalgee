using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.Persistence;

/// <summary>The rights and index of the migration <c>Ms13ImportExport</c> on a real database (tech spec 3.6).</summary>
[Collection(PostgresCollection.Name)]
[Trait("Batch", "WB-1.3.3")]
[Trait("Scenario", "BE-T-145")]
public sealed class ImportExportMigrationTests
{
    private readonly PostgresFixture _postgres;

    public ImportExportMigrationTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Migrations_MakeTheRateChangesAppendOnly_AndPurgeable()
    {
        var application = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(application);

        await using var app = new NpgsqlConnection(application);
        await app.OpenAsync();
        foreach (var sql in new[] { "update tax_rate_changes set new_igst = 1", "delete from tax_rate_changes", "truncate tax_rate_changes" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(app, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        await using var purge = new NpgsqlConnection(PostgresFixture.AsPurge(application));
        await purge.OpenAsync();
        await RunAsync(purge, "delete from tax_rate_changes");

        await using var index = new NpgsqlCommand(
            "select count(*) from pg_indexes where schemaname = 'public' and indexname = 'ix_tax_rate_changes_company_changed'", app);
        Assert.Equal(1L, await index.ExecuteScalarAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task Migrations_MakeTheImportTablesTheApplications_AndPurgeable()
    {
        var application = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(application);

        await using var app = new NpgsqlConnection(application);
        await app.OpenAsync();
        foreach (var sql in new[] { "update import_jobs set total_rows = 1", "update import_rows set row_number = 1", "delete from import_rows", "delete from import_jobs" })
        {
            await RunAsync(app, sql);
        }

        await using var purge = new NpgsqlConnection(PostgresFixture.AsPurge(application));
        await purge.OpenAsync();
        await RunAsync(purge, "delete from import_rows where company_id = gen_random_uuid()");
        await RunAsync(purge, "delete from import_jobs where company_id = gen_random_uuid()");

        await using var indexes = new NpgsqlCommand(
            """
            select count(*) from pg_indexes where schemaname = 'public' and indexname in
            ('ix_import_jobs_company_created', 'ix_import_jobs_running', 'ix_import_jobs_created',
             'ux_import_rows_job_row', 'ix_import_rows_job_status_row', 'ix_import_rows_job_key')
            """,
            app);
        Assert.Equal(6L, await indexes.ExecuteScalarAsync());
    }

    private static async Task RunAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
