using System.Diagnostics;

using Kalgee.Application.Common;
using Kalgee.Application.Imports;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Imports;

/// <summary>
/// Runs one step of a job in its own scope, whose tenant, acting user and impersonation flag are the job's, so that permissions
/// and the audit trail are that user's (SEC-BE-018). The audit entries carry the job id as their trace id.
/// </summary>
public sealed partial class ImportRunner
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ImportRunner> _logger;

    public ImportRunner(IServiceScopeFactory scopes, ILogger<ImportRunner> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public static string TraceId(Guid jobId) => $"import:{jobId:N}";

    /// <summary>The jobs that were running when the process stopped.</summary>
    public async Task<IReadOnlyList<Guid>> ListRunningAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ImportMaintenance>().ListRunningAsync(cancellationToken);
    }

    /// <returns>False when the job was locked elsewhere and nothing was done.</returns>
    public async Task<bool> RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        ImportJobOwner? owner;
        await using (var scope = _scopes.CreateAsyncScope())
        {
            owner = await scope.ServiceProvider.GetRequiredService<ImportMaintenance>().FindOwnerAsync(jobId, cancellationToken);
        }

        if (owner is null)
        {
            return true;
        }

        var done = true;
        try
        {
            await InScopeAsync(jobId, owner, async processor => done = await processor.ProcessAsync(jobId, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type only: the message of a database error can hold cell values (SEC-BE-014).
            LogFailed(jobId, ex.GetType().FullName ?? "Exception", Activity.Current?.Id ?? TraceId(jobId));
            await InScopeAsync(jobId, owner, processor => processor.FailAsync(jobId, cancellationToken));
        }

        return done;
    }

    private async Task InScopeAsync(Guid jobId, ImportJobOwner owner, Func<ImportProcessor, Task> step)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RequestContext>();
        context.CompanyId = owner.CompanyId;
        context.UserId = owner.UserId;
        context.RoleKind = owner.RoleKind;
        context.ViaImpersonation = owner.ViaImpersonation;
        context.TraceId = TraceId(jobId);
        await step(scope.ServiceProvider.GetRequiredService<ImportProcessor>());
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Import job {JobId} failed with {ExceptionType} (traceId {TraceId})")]
    private partial void LogFailed(Guid jobId, string exceptionType, string traceId);
}
