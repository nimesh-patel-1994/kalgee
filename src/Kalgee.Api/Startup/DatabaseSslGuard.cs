using Npgsql;

namespace Kalgee.Api.Startup;

/// <summary>
/// SEC-002: outside Development the API does not start unless its database connections require TLS
/// (<c>SSL Mode=Require</c>, <c>VerifyCA</c> or <c>VerifyFull</c>). The message never carries the connection string.
/// </summary>
public sealed class DatabaseSslGuard : IHostedLifecycleService
{
    private static readonly string[] ConnectionNames = ["Default", "Purge"];

    private readonly IConfiguration _configuration;

    public DatabaseSslGuard(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        foreach (var name in ConnectionNames)
        {
            if (_configuration.GetConnectionString(name) is { Length: > 0 } connectionString
                && new NpgsqlConnectionStringBuilder(connectionString).SslMode is not (SslMode.Require or SslMode.VerifyCA or SslMode.VerifyFull))
            {
                throw new InvalidOperationException(
                    $"Connection string '{name}' must require TLS outside Development: add SSL Mode=Require (or VerifyCA, VerifyFull).");
            }
        }

        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
