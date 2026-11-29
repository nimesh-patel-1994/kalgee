using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Jobs;

/// <summary>
/// Runs the registered <see cref="IScheduledJob"/>s (TS-008 step 6): one holder of a job at a time across instances (PostgreSQL
/// advisory lock), a scope for every item, and a <c>job_runs</c> row for every run.
/// </summary>
public sealed partial class JobRunner
{
    private const int MaxErrorLength = 2000;

    private readonly IServiceScopeFactory _scopes;
    private readonly IClock _clock;
    private readonly ILogger<JobRunner> _logger;

    public JobRunner(IServiceScopeFactory scopes, IClock clock, ILogger<JobRunner> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>The name behind the advisory lock of a job.</summary>
    public static string LockName(string job) => "kalgee:job:" + job;

    public async Task RunAllAsync(CancellationToken cancellationToken)
    {
        List<string> names;
        using (var scope = _scopes.CreateScope())
        {
            names = [.. scope.ServiceProvider.GetServices<IScheduledJob>().Select(j => j.Name)];
        }

        foreach (var name in names)
        {
            try
            {
                await RunAsync(name, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The database could not be reached or the run could not be recorded; the next tick tries again.
                LogRunFailed(ex, name);
            }
        }
    }

    /// <returns>False when another holder is running the job.</returns>
    public async Task<bool> RunAsync(string job, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // A session lock belongs to its connection, so this one stays open for the whole run.
        await db.Database.OpenConnectionAsync(cancellationToken);
        var key = LockName(job);
        var locked = await db.Database
            .SqlQuery<bool>($"select pg_try_advisory_lock(hashtextextended({key}, 0)) as \"Value\"")
            .ToListAsync(cancellationToken);
        if (!locked[0])
        {
            return false;
        }

        try
        {
            var run = new JobRun { Job = job, StartedAt = _clock.UtcNow };
            db.JobRuns.Add(run);
            await db.SaveChangesAsync(cancellationToken);
            await ExecuteAsync(run, cancellationToken);
            run.FinishedAt = _clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            await db.Database.ExecuteSqlAsync($"select pg_advisory_unlock(hashtextextended({key}, 0))", CancellationToken.None);
        }

        return true;
    }

    private async Task ExecuteAsync(JobRun run, CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        IReadOnlyList<Guid> due = [];
        try
        {
            using var scope = _scopes.CreateScope();
            due = await Job(scope, run.Job).ListDueAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRunFailed(ex, run.Job);
            errors.Add(ex.GetType().Name);
        }

        var changed = 0;
        var failed = 0;
        foreach (var id in due)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                if (await Job(scope, run.Job).ProcessAsync(id, cancellationToken))
                {
                    changed++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogItemFailed(ex, run.Job, id);
                failed++;
                errors.Add($"{id}: {ex.GetType().Name}");
            }
        }

        var error = string.Join("; ", errors);
        run.Succeeded = errors.Count == 0;
        run.Counts = JsonSerializer.Serialize(new { due = due.Count, changed, failed });
        run.Error = errors.Count == 0 ? null : error[..Math.Min(error.Length, MaxErrorLength)];
    }

    private static IScheduledJob Job(IServiceScope scope, string name) =>
        scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == name);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed")]
    private partial void LogRunFailed(Exception ex, string job);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed for record {RecordId}")]
    private partial void LogItemFailed(Exception ex, string job, Guid recordId);
}

/// <summary>Ticks the runner at the start and every 15 minutes (TS-008 step 6).</summary>
public sealed class JobSchedulerService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly JobRunner _runner;

    public JobSchedulerService(JobRunner runner)
    {
        _runner = runner;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await _runner.RunAllAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
