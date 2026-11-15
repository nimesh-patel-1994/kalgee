using Kalgee.Application.Common;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Idempotency;

/// <summary>Deletes expired idempotency keys once a day (TS-001).</summary>
public sealed partial class IdempotencyCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<IdempotencyCleanupService> _logger;

    public IdempotencyCleanupService(IServiceScopeFactory scopes, ILogger<IdempotencyCleanupService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <summary>One cleanup pass; returns the number of deleted keys.</summary>
    public static async Task<int> CleanAsync(AppDbContext db, IClock clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.UtcNow;
        return await db.IdempotencyKeys.Where(k => k.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var deleted = await CleanAsync(
                    scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                    scope.ServiceProvider.GetRequiredService<IClock>(),
                    stoppingToken);
                LogCleaned(deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Idempotency cleanup removed {Deleted} expired keys")]
    private partial void LogCleaned(int deleted);

    [LoggerMessage(Level = LogLevel.Error, Message = "Idempotency cleanup failed")]
    private partial void LogFailed(Exception ex);
}
