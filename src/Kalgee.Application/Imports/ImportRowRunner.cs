using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Importing;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kalgee.Application.Imports;

/// <summary>The cells and errors of a row as the database keeps them.</summary>
public static class ImportRowJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Values(IReadOnlyDictionary<string, string?> values) => JsonSerializer.Serialize(values, Options);

    public static Dictionary<string, string?> ValuesOf(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return JsonSerializer.Deserialize<Dictionary<string, string?>>(row.Values, Options)!;
    }

    public static string? Errors(IReadOnlyList<ImportRowErrorDto> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return errors.Count == 0 ? null : JsonSerializer.Serialize(errors, Options);
    }

    public static IReadOnlyList<ImportRowErrorDto> ErrorsOf(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Errors is null ? [] : JsonSerializer.Deserialize<List<ImportRowErrorDto>>(row.Errors, Options)!;
    }

    /// <summary>The errors found when the file was read; they stay with a cell until its value is replaced.</summary>
    public static IEnumerable<ImportRowErrorDto> FileErrorsOf(ImportRow row) =>
        ErrorsOf(row).Where(e => e.Code is ImportProblemCodes.FormulaNotAllowed or ImportProblemCodes.ValueTooLong);
}

/// <summary>What a pass found out about one row; <see cref="Errors"/> is empty for a valid one.</summary>
public sealed record ImportRowResult(string? NaturalKey, ImportOutcome? Outcome, IReadOnlyList<ImportRowErrorDto> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// The one pass over the rows of a file, for validation and for import alike (TS-015 steps 5 to 7): each row is applied through
/// the master services inside the caller's transaction, so that a later row sees the earlier valid ones. A refused row is taken
/// back to its savepoint. The caller rolls the transaction back (validation) or commits it (confirm). The change tracker is
/// cleared after every row, so the caller reads its own records again afterwards.
/// </summary>
public sealed class ImportRowRunner
{
    private const string RowSavepoint = "import_row";

    private readonly IAppDbContext _db;

    public ImportRowRunner(IAppDbContext db)
    {
        _db = db;
    }

    /// <param name="definition">The definition of the job's entity.</param>
    /// <param name="rows">Rows of one job; all of them count for repeated natural keys.</param>
    /// <param name="apply">The rows to check and apply.</param>
    /// <param name="cancellationToken">Cancels the pass.</param>
    public async Task<Dictionary<Guid, ImportRowResult>> RunAsync(
        IImportDefinition definition, IReadOnlyList<ImportRow> rows, Func<ImportRow, bool> apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(apply);
        var transaction = _db.Database.CurrentTransaction ?? throw new InvalidOperationException("A pass over import rows needs a transaction.");
        _db.ChangeTracker.Clear();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var prepared = new List<(ImportRow Row, ImportValues Values, string? Key, bool Repeat)>(rows.Count);
        foreach (var row in rows.OrderBy(r => r.RowNumber))
        {
            var values = new ImportValues(ImportRowJson.ValuesOf(row));
            var key = definition.NaturalKey(values);
            prepared.Add((row, values, key, key is not null && !seen.Add(key)));
        }

        var results = new Dictionary<Guid, ImportRowResult>();
        foreach (var (row, values, key, repeat) in prepared.Where(p => apply(p.Row)).OrderBy(p => definition.Pass(p.Values)).ThenBy(p => p.Row.RowNumber))
        {
            var errors = ImportRowJson.FileErrorsOf(row).ToList();
            errors.AddRange(definition.Columns
                .Where(c => c.Required && values.Text(c.Key) is null && errors.All(e => e.Column != c.Key))
                .Select(c => new ImportRowErrorDto(ImportProblemCodes.Required, $"{c.Key} is required.") { Column = c.Key }));
            if (repeat)
            {
                errors.Add(new ImportRowErrorDto(ImportProblemCodes.DuplicateInFile, "An earlier row of the file names the same record."));
            }

            results[row.Id] = errors.Count > 0
                ? new ImportRowResult(key, null, errors)
                : await ApplyAsync(transaction, definition, values, key, cancellationToken);
        }

        return results;
    }

    private async Task<ImportRowResult> ApplyAsync(
        IDbContextTransaction transaction, IImportDefinition definition, ImportValues values, string? key, CancellationToken cancellationToken)
    {
        await transaction.CreateSavepointAsync(RowSavepoint, cancellationToken);
        try
        {
            var outcome = await definition.ApplyAsync(values, cancellationToken);
            await transaction.ReleaseSavepointAsync(RowSavepoint, cancellationToken);
            return new ImportRowResult(key, outcome, []);
        }
        catch (Exception ex) when (ex is ImportRowException or AppException or DbUpdateConcurrencyException)
        {
            await transaction.RollbackToSavepointAsync(RowSavepoint, cancellationToken);
            await transaction.ReleaseSavepointAsync(RowSavepoint, cancellationToken);
            return new ImportRowResult(key, null, ErrorsOf(definition, ex));
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }
    }

    private static IReadOnlyList<ImportRowErrorDto> ErrorsOf(IImportDefinition definition, Exception refusal) => refusal switch
    {
        ImportRowException row => row.Errors,
        ValidationFailedException invalid => [.. invalid.Errors.SelectMany(e => e.Value.Select(message =>
            new ImportRowErrorDto(ImportProblemCodes.InvalidValue, message) { Column = definition.Columns.Any(c => c.Key == e.Key) ? e.Key : null }))],
        AppException app => [new ImportRowErrorDto(app.Code, app.Message) { Column = definition.ColumnOf(app.Code) }],
        _ => [new ImportRowErrorDto("conflict-version", "The record was changed by someone else while the file was processed.")],
    };
}
