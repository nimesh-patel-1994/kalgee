using System.Security.Cryptography;

using Kalgee.Application.Common;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Npgsql;

using Testcontainers.PostgreSql;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// One PostgreSQL 17 container for the whole test run; every test class gets its own empty database in it. The roles are those of
/// a real installation (BE-064): the owner creates the schema, and the API under test signs in as the application role, both made
/// by <c>ops/db/roles.sql</c>.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string OwnerRole = "kalgee";
    public const string AppRole = "kalgee_app";
    public const string PurgeRole = "kalgee_purge";

    // Random per test run, so no password is written in the tests.
    private static readonly string OwnerPassword = RandomPassword(); // secret-scan:ignore (random)
    private static readonly string AppPassword = RandomPassword(); // secret-scan:ignore (random)
    private static readonly string PurgePassword = RandomPassword(); // secret-scan:ignore (random)

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithUsername(OwnerRole)
        .WithPassword(OwnerPassword)
        // Room for the pooled connections of one test (application, owner and purge role).
        // A throwaway database: no disk flushes. Creating a database for every test made Docker's virtual disk stall for tens of
        // seconds under load, which failed a few tests in every full run with a database timeout.
        .WithCommand("-c", "max_connections=300", "-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await _container.CopyAsync(await File.ReadAllBytesAsync(RolesScriptPath()), "/tmp/roles.sql");
        var (exitCode, error) = await RunRolesScriptAsync(AppPassword, PurgePassword);
        if (exitCode != 0)
        {
            throw new InvalidOperationException("ops/db/roles.sql failed: " + error);
        }
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Runs <c>ops/db/roles.sql</c> with psql inside the container, as the compose service does; null leaves a password unset.</summary>
    public async Task<(long ExitCode, string Error)> RunRolesScriptAsync(string? appPassword, string? purgePassword)
    {
        List<string> command = ["env"];
        if (appPassword is not null)
        {
            command.Add("KALGEE_APP_PASSWORD=" + appPassword);
        }

        if (purgePassword is not null)
        {
            command.Add("KALGEE_PURGE_PASSWORD=" + purgePassword);
        }

        command.AddRange(["psql", "-X", "-q", "-U", OwnerRole, "-d", "postgres", "-f", "/tmp/roles.sql"]);
        var result = await _container.ExecAsync(command);
        return (result.ExitCode ?? -1, result.Stderr);
    }

    /// <summary>Runs the real script again with the passwords of this run.</summary>
    public Task<(long ExitCode, string Error)> RerunRolesScriptAsync() => RunRolesScriptAsync(AppPassword, PurgePassword);

    /// <summary>The same database for the owner: set-up DDL of the tests, never the API under test.</summary>
    public static string AsOwner(string connectionString) => As(connectionString, OwnerRole, OwnerPassword);

    public static string AsPurge(string connectionString) => As(connectionString, PurgeRole, PurgePassword);

    /// <summary>Applies the migrations as the owner, optionally only up to <paramref name="target"/>.</summary>
    public static async Task MigrateAsOwnerAsync(string connectionString, string? target = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(AsOwner(connectionString), npgsql => npgsql.MigrationsAssembly(InfrastructureServiceCollectionExtensions.MigrationsAssembly))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var db = new AppDbContext(options, new RequestContext());
        await db.Database.MigrateAsync(target);
    }

    /// <summary>Creates an empty database and returns the application role's connection string to it.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        // Connections are pooled: without pooling a full run opened so many sockets to the container that Windows ran short of
        // ports and tests failed with database timeouts. The idle connections to earlier databases are closed here, so they do
        // not add up on the server.
        NpgsqlConnection.ClearAllPools();

        var name = "kalgee_" + Guid.NewGuid().ToString("N");
        await using (var connection = await OpenAdminAsync())
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE {name}";
            await command.ExecuteNonQueryAsync();
        }

        // On Windows a new connection through Docker's port forwarding now and then takes longer than the 15 s default, which
        // failed a different handful of tests on every full run.
        var owned = new NpgsqlConnectionStringBuilder(ContainerConnectionString()) { Database = name, MaxPoolSize = 50, Timeout = ConnectSeconds, CommandTimeout = ConnectSeconds * 2 };
        return As(owned.ToString(), AppRole, AppPassword);
    }

    // The schema of a new database is created with one command per table; on a busy computer that passed the 30 s default of
    // Npgsql, which failed four tests in the full run.
    private const int ConnectSeconds = 60;

    /// <summary>The container is published on 127.0.0.1 only: a host name of <c>localhost</c> makes Windows try IPv6 first and wait for it to fail on every new connection.</summary>
    private string ContainerConnectionString() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Host = "127.0.0.1" }.ToString();

    /// <summary>A stalled connection attempt may never complete, so the set-up connection is tried again on a new socket.</summary>
    private async Task<NpgsqlConnection> OpenAdminAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(ContainerConnectionString()) { Timeout = ConnectSeconds / 3 }.ToString();
        for (var attempt = 1; ; attempt++)
        {
            var connection = new NpgsqlConnection(admin);
            try
            {
                await connection.OpenAsync();
                return connection;
            }
            catch (NpgsqlException) when (attempt < 4)
            {
                await connection.DisposeAsync();
            }
        }
    }

    private static string As(string connectionString, string role, string password) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Username = role, Password = password }.ToString(); // secret-scan:ignore (variable)

    private static string RandomPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private static string RolesScriptPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Kalgee.sln not found."), "ops", "db", "roles.sql");
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
