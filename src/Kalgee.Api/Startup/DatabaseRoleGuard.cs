using System.Collections.Concurrent;
using System.Data.Common;

using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Npgsql;

namespace Kalgee.Api.Startup;

/// <summary>
/// SEC-BE-009, TS-021: the API runs only with a database role that holds data rights. At start, before any other background
/// service, it refuses a role that is a superuser, may create roles or databases, bypass row security or replicate, is a member of
/// any role, owns a table, or may create objects in the schema or schemas in the database. When the database cannot be reached at
/// start the API starts (the health check reports it) and the same check runs on the first connection that opens, before any
/// statement of the API. Each connection string is checked on its own. No setting turns the guard off.
/// </summary>
public sealed partial class DatabaseRoleGuard : DbConnectionInterceptor, IHostedLifecycleService
{
    // session_user too: a connection that only switched roles (Options=-c role=...) can switch back.
    private const string RoleQuery = """
        select current_user::text,
               exists (select 1 from pg_roles where rolname in (current_user, session_user) and rolsuper),
               current_user <> session_user,
               exists (select 1 from pg_class c join pg_namespace n on n.oid = c.relnamespace
                       where c.relkind in ('r', 'p') and n.nspname <> 'information_schema' and n.nspname not like 'pg\_%'
                         and pg_has_role(current_user, c.relowner, 'MEMBER')),
               has_schema_privilege('public', 'CREATE'),
               exists (select 1 from pg_roles where rolname in (current_user, session_user)
                       and (rolcreaterole or rolcreatedb or rolbypassrls or rolreplication)),
               exists (select 1 from pg_auth_members m join pg_roles r on r.oid = m.member
                       where r.rolname in (current_user, session_user)),
               has_database_privilege(current_database(), 'CREATE')
        """;

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<DatabaseRoleGuard> _logger;
    // Keyed by the connection string of an open connection (Npgsql has removed the password from it by then).
    private readonly ConcurrentDictionary<string, bool> _verified = new(StringComparer.Ordinal);

    public DatabaseRoleGuard(IServiceScopeFactory scopes, ILogger<DatabaseRoleGuard> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        // Opened directly, not through EF Core, so that the interceptor below does not run a second check.
        var connection = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetDbConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);
            await VerifyAsync(connection, cancellationToken);
        }
        catch (NpgsqlException ex) when (ex.IsTransient)
        {
            LogDeferred(ex.GetType().Name);
        }
        catch (NpgsqlException ex)
        {
            // A missing role, a wrong or missing password, a missing database. Only the role name and the error code are reported:
            // the driver's message can hold connection details (SEC-006).
            var role = new NpgsqlConnectionStringBuilder(connection.ConnectionString).Username;
            throw Refuse($"it cannot use the database as role '{role}' (error {ex.SqlState ?? "before sign-in"}). Run ops/db/roles.sql and check ConnectionStrings__Default.");
        }
        finally
        {
            await connection.CloseAsync();
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (_verified.ContainsKey(connection.ConnectionString))
        {
            return;
        }

        try
        {
            await VerifyAsync(connection, cancellationToken);
        }
        catch
        {
            // Left open, the connection would be used again without this check.
            await connection.CloseAsync();
            throw;
        }
    }

    /// <summary>The API opens connections asynchronously only; a synchronous open must not get past an unverified role.</summary>
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (!_verified.ContainsKey(connection.ConnectionString))
        {
            connection.Close();
            throw new InvalidOperationException("The database role is not verified yet; open the connection asynchronously.");
        }
    }

    private async Task VerifyAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        string role;
        var problems = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = RoleQuery;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            role = reader.GetString(0);
            string[] reasons =
            [
                "is a superuser", "was switched to from another role", "owns application tables", "may create objects in the schema",
                "may create roles or databases, bypass row security or replicate", "is a member of another role",
                "may create schemas in the database",
            ];
            problems.AddRange(reasons.Where((_, i) => reader.GetBoolean(i + 1)));
        }

        if (problems.Count > 0)
        {
            throw Refuse(
                $"the database role '{role}' {string.Join(", ", problems)}. Set ConnectionStrings__Default to the application role (kalgee_app).");
        }

        _verified[connection.ConnectionString] = true;
    }

    private InvalidOperationException Refuse(string reason)
    {
        LogRefused(reason);
        return new InvalidOperationException("The API refuses to start: " + reason);
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "The API refuses to start: {Reason}")]
    private partial void LogRefused(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database not reachable at start ({ExceptionType}); its role is checked on the first connection")]
    private partial void LogDeferred(string exceptionType);
}

public static class DatabaseRoleGuardExtensions
{
    public static IServiceCollection AddDatabaseRoleGuard(this IServiceCollection services)
    {
        services.AddSingleton<DatabaseRoleGuard>();
        services.AddSingleton<IDbConnectionInterceptor>(sp => sp.GetRequiredService<DatabaseRoleGuard>());
        services.AddHostedService(sp => sp.GetRequiredService<DatabaseRoleGuard>());
        return services;
    }
}
