using Npgsql;

namespace Kalgee.DevSeed;

/// <summary>Demo accounts must never reach a shared or production database: only Development, only a database on this machine.</summary>
public static class DevSeedGuard
{
    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    /// <returns>Why seeding is refused, or null when it may run. The message never repeats the connection string.</returns>
    public static string? Refusal(string environmentName, string? connectionString)
    {
        if (!string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
        {
            return "The environment is not Development (set DOTNET_ENVIRONMENT=Development).";
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return "Set ConnectionStrings__Default.";
        }

        string? host;
        try
        {
            host = new NpgsqlConnectionStringBuilder(connectionString).Host;
        }
        catch (ArgumentException)
        {
            return "ConnectionStrings__Default is not a valid PostgreSQL connection string.";
        }

        // A list of hosts is allowed only when every one of them is local.
        return !string.IsNullOrWhiteSpace(host) && host.Split(',').All(h => LocalHosts.Contains(h.Trim(), StringComparer.OrdinalIgnoreCase))
            ? null
            : "The database host is not local (use localhost, 127.0.0.1 or ::1).";
    }
}
