using System.Security.Cryptography;

using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;
using Kalgee.Domain.Importing;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Imports;

/// <summary>
/// The requests of the import framework (TS-015 steps 2, 3, 6 and 7). The endpoints check <c>&lt;entity&gt;:create</c>; the tenant
/// filter makes a job of another company "not found".
/// </summary>
[AllowCrossTenantQuery("The names of those who uploaded and confirmed the company's own job; a Super Admin 'logged in as' it has no company.")]
public sealed class ImportService
{
    private readonly IAppDbContext _db;
    private readonly ImportDefinitionRegistry _definitions;
    private readonly ImportRowRunner _runner;
    private readonly ISpreadsheetReader _reader;
    private readonly ISpreadsheetWriter _writer;
    private readonly IImportDispatcher _dispatcher;
    private readonly PermissionService _permissions;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public ImportService(
        IAppDbContext db,
        ImportDefinitionRegistry definitions,
        ImportRowRunner runner,
        ISpreadsheetReader reader,
        ISpreadsheetWriter writer,
        IImportDispatcher dispatcher,
        PermissionService permissions,
        RequestContext request,
        IClock clock)
    {
        _db = db;
        _definitions = definitions;
        _runner = runner;
        _reader = reader;
        _writer = writer;
        _dispatcher = dispatcher;
        _permissions = permissions;
        _request = request;
        _clock = clock;
    }

    public SpreadsheetFile Template(string entity, string? format)
    {
        var definition = _definitions.Get(entity);
        var type = ImportFormats.Parse(format);
        return new SpreadsheetFile(
            _writer.WriteTemplate(type, entity, definition.Columns, definition.Examples),
            ImportFormats.ContentType(type),
            $"{entity}-template.{ImportFormats.Extension(type)}");
    }

    public async Task<ImportJobDto> UploadAsync(string entity, string originalName, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalName);
        ArgumentNullException.ThrowIfNull(content);
        var definition = _definitions.Get(entity);
        var file = ImportFileParser.Parse(_reader, originalName, content, definition.Columns);
        var hash = SHA256.HashData(content);
        var earlier = await _db.ImportJobs
            .Where(j => j.Entity == definition.Entity && j.Status == ImportJobStatus.Completed && j.FileSha256 == hash)
            .OrderByDescending(j => j.CreatedAt)
            .Select(j => (Guid?)j.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var job = new ImportJob
        {
            Entity = definition.Entity,
            Format = file.Format,
            FileName = FileName(originalName),
            FileSha256 = hash,
            TotalRows = file.Rows.Count,
            DuplicateOfJobId = earlier,
        };
        _db.ImportJobs.Add(job);
        _db.ImportRows.AddRange(file.Rows.Select(r => new ImportRow
        {
            ImportJobId = job.Id,
            RowNumber = r.Number,
            Values = ImportRowJson.Values(r.Values),
            Errors = ImportRowJson.Errors(r.Errors),
        }));
        // One save is one transaction: the job and all its rows, or nothing.
        await _db.SaveChangesAsync(cancellationToken);

        var result = await ToDtoAsync(job, cancellationToken);
        // Stored already: a caller who hangs up now must not leave the job waiting for a restart.
        await _dispatcher.DispatchAsync(job.Id, CancellationToken.None);
        return result;
    }

    public async Task<ImportJobDto> GetAsync(Guid jobId, CancellationToken cancellationToken) =>
        await ToDtoAsync(await FindAsync(jobId, cancellationToken), cancellationToken);

    /// <summary>For the authorisation of the job routes: the entity of an own job, or null.</summary>
    public async Task<string?> FindEntityAsync(Guid jobId, CancellationToken cancellationToken) =>
        await _db.ImportJobs.Where(j => j.Id == jobId).Select(j => (ImportEntity?)j.Entity).FirstOrDefaultAsync(cancellationToken) is { } entity
            ? ImportDefinitionRegistry.NameOf(entity)
            : null;

    /// <summary>TS-015.Q2: in file order, by status.</summary>
    public async Task<PageResult<ImportRowDto>> ListRowsAsync(Guid jobId, int? page, int? pageSize, string? status, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        ImportRowStatus? wanted = status switch
        {
            null or "" => null,
            "pending" => ImportRowStatus.Pending,
            "valid" => ImportRowStatus.Valid,
            "invalid" => ImportRowStatus.Invalid,
            "imported" => ImportRowStatus.Imported,
            "skipped" => ImportRowStatus.Skipped,
            _ => throw new ValidationFailedException("status", "status is pending, valid, invalid, imported or skipped."),
        };
        await FindAsync(jobId, cancellationToken);
        var rows = _db.ImportRows.AsNoTracking().Where(r => r.ImportJobId == jobId);
        if (wanted is { } only)
        {
            rows = rows.Where(r => r.Status == only);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var items = await rows.OrderBy(r => r.RowNumber).Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);
        return PageResult<ImportRowDto>.From([.. items.Select(ToDto)], request, total);
    }

    /// <summary>Replaces cells of one row and checks that row at once, against the data and the rows it refers to.</summary>
    public async Task<ImportRowDto> FixRowAsync(Guid jobId, Guid rowId, ImportRowFixRequest fix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fix);
        // Refused at once, without waiting for a step that is running.
        EnsureEditable(await PeekAsync(jobId, cancellationToken));
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.LockImportJobAsync(jobId, cancellationToken);
        var job = await FindAsync(jobId, cancellationToken);
        EnsureEditable(job);
        var row = await _db.ImportRows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rowId && r.ImportJobId == jobId, cancellationToken)
            ?? throw new NotFoundException();
        RowVersion.Ensure(row, fix.Version);
        var definition = _definitions.Get(job.Entity);
        var (values, fileErrors) = Replace(definition, row, fix.Values);

        var changed = new ImportRow { ImportJobId = jobId, RowNumber = row.RowNumber, Values = ImportRowJson.Values(values), Errors = ImportRowJson.Errors(fileErrors) };
        var cells = new ImportValues(values);
        var key = definition.NaturalKey(cells);
        var references = definition.References(cells).ToList();
        var others = await _db.ImportRows.AsNoTracking()
            .Where(r => r.ImportJobId == jobId && r.Id != rowId
                && ((r.Status == ImportRowStatus.Valid && references.Contains(r.NaturalKey!)) || (key != null && r.NaturalKey == key && r.RowNumber < row.RowNumber)))
            .ToListAsync(cancellationToken);

        await transaction.CreateSavepointAsync("import_fix", cancellationToken);
        var results = await _runner.RunAsync(
            definition, [.. others, changed], r => r.Id == changed.Id || (r.Status == ImportRowStatus.Valid && references.Contains(r.NaturalKey!)), cancellationToken);
        await transaction.RollbackToSavepointAsync("import_fix", cancellationToken);
        _db.ChangeTracker.Clear();

        var result = results[changed.Id];
        var stored = await _db.ImportRows.FirstAsync(r => r.Id == rowId, cancellationToken);
        job = await _db.ImportJobs.FirstAsync(j => j.Id == jobId, cancellationToken);
        // Read again: it must not have left the preview while the row was checked.
        EnsureEditable(job);
        var wasValid = stored.Status == ImportRowStatus.Valid;
        stored.Values = changed.Values;
        stored.Status = result.IsValid ? ImportRowStatus.Valid : ImportRowStatus.Invalid;
        stored.Action = result.Outcome?.Action;
        stored.TargetId = result.Outcome is { Action: not ImportRowAction.Create } outcome ? outcome.TargetId : null;
        stored.NaturalKey = result.NaturalKey;
        stored.Errors = ImportRowJson.Errors(result.Errors);
        var difference = (result.IsValid ? 1 : 0) - (wasValid ? 1 : 0);
        job.ValidRows += difference;
        job.InvalidRows -= difference;
        // Written even when the counts stay, so that a confirm made with the old version is refused.
        _db.Entry(job).Property(j => j.ValidRows).IsModified = true;
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToDto(stored);
    }

    /// <summary>Runs the whole pass again in the background: rows that refer to a fixed row change too.</summary>
    public async Task<ImportJobDto> RevalidateAsync(Guid jobId, CancellationToken cancellationToken)
    {
        // Refused at once, without waiting for a step that is running.
        EnsureEditable(await PeekAsync(jobId, cancellationToken));
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // Waits for a row fix in progress, so that the fix cannot write over the new status.
        await _db.LockImportJobAsync(jobId, cancellationToken);
        var job = await FindAsync(jobId, cancellationToken);
        EnsureEditable(job);
        job.Status = ImportJobStatus.Validating;
        job.ErrorCode = null;
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var result = await ToDtoAsync(job, cancellationToken);
        await _dispatcher.DispatchAsync(job.Id, CancellationToken.None);
        return result;
    }

    /// <returns>Started is false when the job was confirming or completed already: nothing is done again.</returns>
    public async Task<(ImportJobDto Job, bool Started)> ConfirmAsync(Guid jobId, long version, CancellationToken cancellationToken)
    {
        // A replay, or a job that is not ready, is answered at once, without waiting for the running step.
        var seen = await PeekAsync(jobId, cancellationToken);
        if (IsConfirmed(seen))
        {
            return (await ToDtoAsync(seen, cancellationToken), false);
        }

        EnsureReady(seen);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // Waits for a row fix in progress, so that the fix cannot write over the new status.
        await _db.LockImportJobAsync(jobId, cancellationToken);
        var job = await FindAsync(jobId, cancellationToken);
        if (IsConfirmed(job))
        {
            return (await ToDtoAsync(job, cancellationToken), false);
        }

        EnsureReady(job);

        if (job.ValidRows == 0)
        {
            throw new BusinessRuleException(ImportProblemCodes.ImportHasNoValidRows, "There is no valid row to import.");
        }

        var userId = _request.UserId ?? throw new ForbiddenException();
        if (await _db.ImportRows.AnyAsync(r => r.ImportJobId == jobId && r.Status == ImportRowStatus.Valid && r.Action == ImportRowAction.Update, cancellationToken)
            && !(await _permissions.GetEffectiveAsync(userId, cancellationToken)).Permissions.Contains(ImportDefinitionRegistry.NameOf(job.Entity), PermissionAction.Edit))
        {
            throw new ForbiddenException("Rows of the file change existing records, which you may not edit.");
        }

        RowVersion.Ensure(job, version);
        job.Status = ImportJobStatus.Confirming;
        job.ErrorCode = null;
        job.ConfirmedBy = userId;
        job.ConfirmedAt = _clock.UtcNow;
        job.ConfirmedViaImpersonation = _request.ViaImpersonation;
        // Conditional on the row version: of two confirms at once, one wins and the other gets a 409.
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var result = await ToDtoAsync(job, cancellationToken);
        await _dispatcher.DispatchAsync(job.Id, CancellationToken.None);
        return (result, true);
    }

    private static bool IsConfirmed(ImportJob job) => job.Status is ImportJobStatus.Confirming or ImportJobStatus.Completed;

    /// <summary>The job as it is before its lock is taken; not tracked, so that the read under the lock is fresh.</summary>
    private async Task<ImportJob> PeekAsync(Guid jobId, CancellationToken cancellationToken) =>
        await _db.ImportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken) ?? throw new NotFoundException();

    private static void EnsureReady(ImportJob job)
    {
        if (job.Status != ImportJobStatus.Previewed)
        {
            throw new BusinessRuleException(ImportProblemCodes.ImportNotReady, "The file is not ready to be imported.");
        }
    }

    private static void EnsureEditable(ImportJob job)
    {
        if (job.Status != ImportJobStatus.Previewed)
        {
            throw new ConflictException(ImportProblemCodes.ImportNotEditable, "The import cannot be changed now.");
        }
    }

    /// <summary>The cells after a fix, and the errors of the file that stay because their cell was not changed.</summary>
    private static (Dictionary<string, string?> Values, List<ImportRowErrorDto> FileErrors) Replace(
        IImportDefinition definition, ImportRow row, Dictionary<string, string?> replacements)
    {
        var unknown = replacements.Keys.Where(k => definition.Columns.All(c => c.Key != k)).ToList();
        if (unknown.Count > 0)
        {
            throw new ValidationFailedException("values", "values holds only column keys of this import.");
        }

        var values = ImportRowJson.ValuesOf(row);
        var fileErrors = ImportRowJson.FileErrorsOf(row).ToList();
        foreach (var (key, text) in replacements)
        {
            var kept = values.GetValueOrDefault(key);
            // An unchanged formula or cut value is sent back as it was shown.
            if (fileErrors.Any(e => e.Column == key) && string.Equals(text, kept, StringComparison.Ordinal))
            {
                continue;
            }

            var value = ImportFileParser.Normalise(text);
            // An empty value for a column the file did not have leaves it absent, so the record keeps what it has.
            if (value is null && !values.ContainsKey(key))
            {
                continue;
            }

            values[key] = value;
            if (!string.Equals(value, kept, StringComparison.Ordinal))
            {
                fileErrors.RemoveAll(e => e.Column == key);
            }
        }

        return (values, fileErrors);
    }

    /// <summary>The name as data: no folders, no control characters, bounded.</summary>
    private static string FileName(string originalName)
    {
        var name = new string([.. originalName[(originalName.LastIndexOfAny(['/', '\\']) + 1)..].Where(c => !char.IsControl(c))]).Trim();
        return name.Length == 0 ? "file"
            : name.Length > ImportJob.MaxFileNameLength ? name[^ImportJob.MaxFileNameLength..]
            : name;
    }

    private static ImportRowDto ToDto(ImportRow row) =>
        new(row.Id, row.RowNumber, row.Status, ImportRowJson.ValuesOf(row), ImportRowJson.ErrorsOf(row), row.Version) { Action = row.Action };

    private async Task<ImportJobDto> ToDtoAsync(ImportJob job, CancellationToken cancellationToken)
    {
        var userIds = new[] { job.CreatedBy, job.ConfirmedBy }.OfType<Guid>().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        var columns = _definitions.Get(job.Entity).Columns
            .Select(c => new ImportColumnDto(c.Key, c.Key, c.Required) { Description = c.Description })
            .ToList();
        return new ImportJobDto(
            job.Id, job.Entity, job.Status, job.Format, job.FileName, job.TotalRows, job.ValidRows, job.InvalidRows, job.ImportedRows,
            job.CreatedCount, job.UpdatedCount, job.UnchangedCount, columns, job.CreatedAt, job.Version)
        {
            DuplicateOfJobId = job.DuplicateOfJobId,
            ErrorCode = job.ErrorCode,
            CreatedByName = job.CreatedBy is { } created ? names.GetValueOrDefault(created) : null,
            ConfirmedAt = job.ConfirmedAt,
            ConfirmedByName = job.ConfirmedBy is { } confirmed ? names.GetValueOrDefault(confirmed) : null,
            CompletedAt = job.CompletedAt,
        };
    }

    private async Task<ImportJob> FindAsync(Guid jobId, CancellationToken cancellationToken) =>
        await _db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken) ?? throw new NotFoundException();
}
