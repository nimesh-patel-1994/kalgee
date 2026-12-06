using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Imports;

/// <summary>Processes the queued jobs one after another; at the start it queues those left running (TS-015 step 4).</summary>
public sealed partial class ImportWorker : BackgroundService
{
    private static readonly TimeSpan BusyDelay = TimeSpan.FromSeconds(1);

    private readonly ImportRunner _runner;
    private readonly ChannelImportDispatcher _dispatcher;
    private readonly ILogger<ImportWorker> _logger;

    public ImportWorker(ImportRunner runner, ChannelImportDispatcher dispatcher, ILogger<ImportWorker> logger)
    {
        _runner = runner;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The host starts without waiting for the database.
        await Task.Yield();
        try
        {
            foreach (var jobId in await _runner.ListRunningAsync(stoppingToken))
            {
                await _dispatcher.DispatchAsync(jobId, stoppingToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRecoveryFailed(ex.GetType().FullName ?? "Exception");
        }

        // shortcut(BE-046): one queue and one worker for all companies, so one company's uploads can keep the others waiting;
        // upgrade when more companies import at once (needs a per-company cap and a problem code in the contract).
        await foreach (var jobId in _dispatcher.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (!await _runner.RunAsync(jobId, stoppingToken))
                {
                    // A request holds the job (a row fix, a confirm): not waited for here, so that other jobs go on.
                    _ = RequeueAsync(jobId, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The job stays running and is queued again at the next start; the worker goes on with the next one.
                LogJobFailed(jobId, ex.GetType().FullName ?? "Exception");
            }
        }
    }

    private async Task RequeueAsync(Guid jobId, CancellationToken stoppingToken)
    {
        await Task.Delay(BusyDelay, stoppingToken);
        await _dispatcher.DispatchAsync(jobId, stoppingToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The running import jobs could not be queued again: {ExceptionType}")]
    private partial void LogRecoveryFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Import job {JobId} could not be processed: {ExceptionType}")]
    private partial void LogJobFailed(Guid jobId, string exceptionType);
}
