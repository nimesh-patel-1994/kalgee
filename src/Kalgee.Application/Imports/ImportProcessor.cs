using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Domain.Access;
using Kalgee.Domain.Importing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Imports;

/// <summary>
/// The background work of one job (TS-015 steps 5 and 7), in a scope whose tenant and user are the job's. The whole step is one
/// transaction that holds the lock of the job: the data of a confirm and the status <c>completed</c> commit together, so a step
/// can be run again after a crash.
/// </summary>
public sealed class ImportProcessor
{
    private const string PassSavepoint = "import_pass";

    private readonly IAppDbContext _db;
    private readonly ImportDefinitionRegistry _definitions;
    private readonly ImportRowRunner _runner;
    private readonly PermissionService _permissions;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public ImportProcessor(
        IAppDbContext db, ImportDefinitionRegistry definitions, ImportRowRunner runner, PermissionService permissions, ICurrentUser currentUser, IClock clock)
    {
        _db = db;
        _definitions = definitions;
        _runner = runner;
        _permissions = permissions;
        _currentUser = currentUser;
        _clock = clock;
    }

    /// <returns>False when the lock of the job is held elsewhere and nothing was done: try again later.</returns>
    public async Task<bool> ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (!await _db.TryLockImportJobAsync(jobId, cancellationToken))
        {
            return false;
        }

        var job = await _db.ImportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not { IsRunning: true })
        {
            return true;
        }

        var confirming = job.Status == ImportJobStatus.Confirming;
        var definition = _definitions.Get(job.Entity);
        var may = confirming ? await PermissionsAsync(job.Entity, cancellationToken) : (Create: true, Edit: true);
        if (!may.Create)
        {
            await SetFailedAsync(jobId, "forbidden", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        var rows = await _db.ImportRows.AsNoTracking().Where(r => r.ImportJobId == jobId).OrderBy(r => r.RowNumber).ToListAsync(cancellationToken);
        // shortcut(BE-046): validation applies the rows and rolls back, so row locks are held for the whole pass (about 20 s for
        // 5,000 rows); upgrade when edits of the same masters wait on an import.
        await transaction.CreateSavepointAsync(PassSavepoint, cancellationToken);
        var results = await _runner.RunAsync(definition, rows, r => !confirming || r.Status == ImportRowStatus.Valid, cancellationToken);

        if (!confirming)
        {
            await transaction.RollbackToSavepointAsync(PassSavepoint, cancellationToken);
            await SaveAsync(jobId, results, KeepPreview, null, cancellationToken);
        }
        else if (results.Values.Any(r => !r.IsValid))
        {
            // Something valid at the preview is not any more: nothing is imported (OQ-32).
            await transaction.RollbackToSavepointAsync(PassSavepoint, cancellationToken);
            await SaveAsync(jobId, results.Where(r => !r.Value.IsValid).ToDictionary(), KeepPreview, ImportProblemCodes.RowsChanged, cancellationToken);
        }
        else if (!may.Edit && results.Values.Any(r => r.Outcome!.Action == ImportRowAction.Update))
        {
            await transaction.RollbackToSavepointAsync(PassSavepoint, cancellationToken);
            await SetFailedAsync(jobId, "forbidden", cancellationToken);
        }
        else
        {
            await CompleteAsync(jobId, results, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Marks a job whose step threw, so that it does not stay running; nothing of the step was kept.</summary>
    public async Task FailAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await _db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not { IsRunning: true })
        {
            return;
        }

        job.ErrorCode = job.Status == ImportJobStatus.Confirming ? ImportProblemCodes.ConfirmError : ImportProblemCodes.ValidationError;
        job.Status = ImportJobStatus.Failed;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static void KeepPreview(ImportRow row, ImportRowResult result)
    {
        row.Status = result.IsValid ? ImportRowStatus.Valid : ImportRowStatus.Invalid;
        row.Action = result.Outcome?.Action;
        // The id of a record that a rolled-back pass created means nothing.
        row.TargetId = result.Outcome is { Action: not ImportRowAction.Create } outcome ? outcome.TargetId : null;
        row.NaturalKey = result.NaturalKey;
        row.Errors = ImportRowJson.Errors(result.Errors);
    }

    /// <summary>The job and its rows after a pass that was rolled back: back to the preview.</summary>
    private async Task SaveAsync(
        Guid jobId, Dictionary<Guid, ImportRowResult> results, Action<ImportRow, ImportRowResult> apply, string? errorCode, CancellationToken cancellationToken)
    {
        var (job, rows) = await ReadAsync(jobId, cancellationToken);
        foreach (var row in rows)
        {
            if (results.TryGetValue(row.Id, out var result))
            {
                apply(row, result);
            }
        }

        job.Status = ImportJobStatus.Previewed;
        job.ErrorCode = errorCode;
        job.ConfirmedAt = null;
        job.ConfirmedBy = null;
        job.ConfirmedViaImpersonation = false;
        Count(job, rows);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task CompleteAsync(Guid jobId, Dictionary<Guid, ImportRowResult> results, CancellationToken cancellationToken)
    {
        var (job, rows) = await ReadAsync(jobId, cancellationToken);
        foreach (var row in rows)
        {
            if (results.TryGetValue(row.Id, out var result))
            {
                row.Status = ImportRowStatus.Imported;
                row.Action = result.Outcome!.Action;
                row.TargetId = result.Outcome.TargetId;
            }
            else
            {
                row.Status = ImportRowStatus.Skipped;
            }
        }

        Count(job, rows);
        job.ImportedRows = results.Count;
        job.CreatedCount = results.Values.Count(r => r.Outcome!.Action == ImportRowAction.Create);
        job.UpdatedCount = results.Values.Count(r => r.Outcome!.Action == ImportRowAction.Update);
        job.UnchangedCount = results.Values.Count(r => r.Outcome!.Action == ImportRowAction.Unchanged);
        job.Status = ImportJobStatus.Completed;
        job.ErrorCode = null;
        job.CompletedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task SetFailedAsync(Guid jobId, string errorCode, CancellationToken cancellationToken)
    {
        var job = await _db.ImportJobs.FirstAsync(j => j.Id == jobId, cancellationToken);
        job.Status = ImportJobStatus.Failed;
        job.ErrorCode = errorCode;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<(ImportJob Job, List<ImportRow> Rows)> ReadAsync(Guid jobId, CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        return (await _db.ImportJobs.FirstAsync(j => j.Id == jobId, cancellationToken),
            await _db.ImportRows.Where(r => r.ImportJobId == jobId).ToListAsync(cancellationToken));
    }

    private static void Count(ImportJob job, List<ImportRow> rows)
    {
        job.TotalRows = rows.Count;
        job.ValidRows = rows.Count(r => r.Status is ImportRowStatus.Valid or ImportRowStatus.Imported);
        job.InvalidRows = rows.Count(r => r.Status is ImportRowStatus.Invalid or ImportRowStatus.Skipped);
    }

    private async Task<(bool Create, bool Edit)> PermissionsAsync(ImportEntity entity, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } userId)
        {
            return (false, false);
        }

        var effective = await _permissions.GetEffectiveAsync(userId, cancellationToken);
        var module = ImportDefinitionRegistry.NameOf(entity);
        return (effective.Permissions.Contains(module, PermissionAction.Create), effective.Permissions.Contains(module, PermissionAction.Edit));
    }
}
