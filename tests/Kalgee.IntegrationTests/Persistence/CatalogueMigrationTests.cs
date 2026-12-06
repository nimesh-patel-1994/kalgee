using Kalgee.IntegrationTests.TestSupport;
using Kalgee.Migrations.Seed;

using Npgsql;

namespace Kalgee.IntegrationTests.Persistence;

/// <summary>The catalogue and tax migrations on a real database: the seed, its second run and the rights (TS-013, TS-014).</summary>
[Collection(PostgresCollection.Name)]
[Trait("Batch", "WB-1.3.2")]
[Trait("Scenario", "BE-T-098")]
public sealed class CatalogueMigrationTests
{
    private readonly PostgresFixture _postgres;

    public CatalogueMigrationTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Migrations_SeedTheTaxMasterOnce_AndTheApplicationRoleOnlyReadsIt()
    {
        var application = await _postgres.CreateDatabaseAsync();
        await PostgresFixture.MigrateAsOwnerAsync(application);

        await using var owner = new NpgsqlConnection(PostgresFixture.AsOwner(application));
        await owner.OpenAsync();
        var seeded = await ScalarAsync(owner, Counts);
        await RunAsync(owner, TaxSeed.Insert);

        Assert.Equal($"1/8/{TaxSeed.HsnCodes().Count}", seeded);
        Assert.Equal(seeded, await ScalarAsync(owner, Counts));
        Assert.True(TaxSeed.HsnCodes().Count > 100);
        Assert.All(TaxSeed.HsnCodes(), h => Assert.Matches("^[0-9]{4}$", h.Code));
        Assert.Equal(TaxSeed.HsnCodes().Count, TaxSeed.HsnCodes().Select(h => h.Code).Distinct().Count());

        await using var app = new NpgsqlConnection(application);
        await app.OpenAsync();
        Assert.Equal(seeded, await ScalarAsync(app, Counts));
        foreach (var sql in new[] { "delete from tax_systems", "update tax_rates set rate = 1", "delete from hsn_codes", "truncate hsn_codes" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(app, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        await using var purge = new NpgsqlConnection(PostgresFixture.AsPurge(application));
        await purge.OpenAsync();
        await RunAsync(purge, "delete from categories; delete from brands; delete from suppliers; delete from company_tax_defaults");

        Assert.Equal("10", await ScalarAsync(
            owner,
            """
            select count(*)::text from pg_indexes where schemaname = 'public' and indexname in (
                'ux_categories_company_parent_name', 'ix_categories_company_parent', 'ix_categories_global_parent', 'ux_brands_company_name',
                'ux_suppliers_company_name', 'ux_suppliers_company_gstin', 'ux_tax_systems_code', 'ux_tax_rates_system_code',
                'ux_hsn_codes_system_code', 'ux_company_tax_defaults_company')
            """));
        Assert.Equal("2", await ScalarAsync(
            owner,
            "select count(*)::text from pg_trigger where tgname in ('trg_global_categories_stays_top', 'trg_categories_global_parent_is_top')"));
    }

    private const string Counts = "select concat_ws('/', (select count(*) from tax_systems), (select count(*) from tax_rates), (select count(*) from hsn_codes))";

    private static async Task<string> ScalarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private static async Task RunAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
