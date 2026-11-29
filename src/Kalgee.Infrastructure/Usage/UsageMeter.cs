using System.Collections.Concurrent;
using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Domain.Usage;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Usage;

/// <summary>
/// Counts API requests per company in memory until the flush adds them to <c>usage_counters</c> (TS-009 step 4).
/// shortcut(BE-025): a process that is killed loses the counts since the last flush; upgrade with a shared counter store when the
/// API runs on more than one instance or the counts are billed.
/// </summary>
public sealed class UsageMeter
{
    private readonly ConcurrentDictionary<(Guid CompanyId, string Period), long> _pending = new();
    private readonly IClock _clock;

    public UsageMeter(IClock clock)
    {
        _clock = clock;
    }

    public void CountRequest(Guid companyId) =>
        Add((companyId, _clock.UtcNow.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture)), 1);

    internal void Add((Guid CompanyId, string Period) key, long count) => _pending.AddOrUpdate(key, count, (_, old) => old + count);

    /// <summary>Removes and returns what has been counted so far.</summary>
    internal List<KeyValuePair<(Guid CompanyId, string Period), long>> Take()
    {
        var taken = new List<KeyValuePair<(Guid CompanyId, string Period), long>>();
        foreach (var key in _pending.Keys)
        {
            if (_pending.TryRemove(key, out var count))
            {
                taken.Add(new(key, count));
            }
        }

        return taken;
    }
}

/// <summary>Writes the meter to the database every 60 seconds and at shutdown.</summary>
public sealed partial class UsageFlushService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly UsageMeter _meter;
    private readonly IServiceScopeFactory _scopes;
    private readonly IClock _clock;
    private readonly ILogger<UsageFlushService> _logger;

    public UsageFlushService(UsageMeter meter, IServiceScopeFactory scopes, IClock clock, ILogger<UsageFlushService> logger)
    {
        _meter = meter;
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Adds the pending counts to their rows; counts that could not be written are kept for the next flush.</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var pending = _meter.Take();
        if (pending.Count == 0)
        {
            return;
        }

        var written = 0;
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = _clock.UtcNow;
            foreach (var ((companyId, period), count) in pending)
            {
                // An upsert, so flushes add up. A company that does not exist is skipped rather than failing for ever.
                await db.Database.ExecuteSqlAsync(
                    $"""
                    insert into usage_counters (id, company_id, metric, period, value, created_at, updated_at)
                    select {Guid.CreateVersion7()}, id, {UsageCounter.ApiRequests}, {period}, {count}, {now}, {now} from companies where id = {companyId}
                    on conflict (company_id, metric, period) do update
                    set value = usage_counters.value + excluded.value, updated_at = excluded.updated_at
                    """,
                    cancellationToken);
                written++;
            }
        }
        catch (Exception ex)
        {
            foreach (var (key, count) in pending.Skip(written))
            {
                _meter.Add(key, count);
            }

            if (ex is OperationCanceledException)
            {
                throw;
            }

            LogFlushFailed(ex);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await FlushAsync(stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The usage counts could not be written; they are kept for the next flush")]
    private partial void LogFlushFailed(Exception ex);
}
