using FluentValidation;

using Kalgee.Domain.Importing;

namespace Kalgee.Application.Imports;

/// <summary>One column of a template; its header is its key.</summary>
public sealed record ImportColumn(string Key, bool Required, string Description);

/// <summary>The cells of one row by column key. A column the file did not have is absent; an empty cell is null.</summary>
public sealed class ImportValues
{
    private readonly IReadOnlyDictionary<string, string?> _values;

    public ImportValues(IReadOnlyDictionary<string, string?> values)
    {
        _values = values;
    }

    /// <summary>The file has the column.</summary>
    public bool Has(string key) => _values.ContainsKey(key);

    public string? Text(string key) => _values.GetValueOrDefault(key) is { Length: > 0 } text ? text : null;

    /// <summary>The cell when the file has the column (an empty one empties the field); otherwise what the record has now.</summary>
    public string? TextOr(string key, string? current) => Has(key) ? Text(key) : current;
}

/// <summary>What the row did, or would do, to the record it names.</summary>
public sealed record ImportOutcome(ImportRowAction Action, Guid TargetId);

/// <summary>A row the definition itself refuses.</summary>
#pragma warning disable CA1032, RCS1194 // always built with its errors
public sealed class ImportRowException : Exception
#pragma warning restore CA1032, RCS1194
{
    public ImportRowException(IReadOnlyList<ImportRowErrorDto> errors)
        : base("The row was refused.")
    {
        Errors = errors;
    }

    public ImportRowException(string? column, string code, string message)
        : this([new ImportRowErrorDto(code, message) { Column = column }])
    {
    }

    public IReadOnlyList<ImportRowErrorDto> Errors { get; }
}

/// <summary>
/// How one master is imported and exported (TS-015 step 1). A definition only turns cells into the requests of its master service:
/// validation, uniqueness, references and writes are that service's (BE-REV-027). Validation of a file is the same call as its
/// import, in a transaction that is rolled back.
/// </summary>
public interface IImportDefinition
{
    ImportEntity Entity { get; }

    IReadOnlyList<ImportColumn> Columns { get; }

    /// <summary>Rows of the template's Example sheet, in column order; made-up data.</summary>
    IReadOnlyList<IReadOnlyList<string>> Examples { get; }

    /// <summary>Null when the cells that name the record are missing.</summary>
    string? NaturalKey(ImportValues values);

    /// <summary>The natural keys of other rows of the file that this row may need.</summary>
    IReadOnlyList<string> References(ImportValues values) => [];

    /// <summary>Rows are applied by pass and then in file order.</summary>
    int Pass(ImportValues values) => 0;

    /// <summary>The column a refusal of the master service is about; null for the whole row.</summary>
    string? ColumnOf(string problemCode);

    /// <summary>
    /// Creates or updates the record of the row through the master service, inside the caller's transaction. Refusals are
    /// <see cref="ImportRowException"/> or the typed errors of the service.
    /// </summary>
    Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken);

    /// <summary>The records matching the <c>q</c> of the list.</summary>
    Task<long> CountAsync(string? q, CancellationToken cancellationToken);

    /// <summary>Those records as rows in column order.</summary>
    Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken);
}

public static class ImportDefinitionExtensions
{
    /// <summary>Runs the request validator of the master; each failure becomes an error of its column.</summary>
    public static void Validate<T>(this IValidator<T> validator, T request, Func<string, string?> columnOf)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(columnOf);
        var result = validator.Validate(request);
        if (!result.IsValid)
        {
            throw new ImportRowException([.. result.Errors.Select(f => (Column: columnOf(f.PropertyName), f.ErrorMessage))
                .Select(f => new ImportRowErrorDto(f.Column == "gstin" ? ImportProblemCodes.InvalidGstin : ImportProblemCodes.InvalidValue, f.ErrorMessage) { Column = f.Column })]);
        }
    }

    /// <summary>The column of a property name of a request: <c>Name</c> is <c>name</c>.</summary>
    public static string CamelCase(string property) =>
        string.IsNullOrEmpty(property) ? property : char.ToLowerInvariant(property[0]) + property[1..];

    /// <summary>The natural key form of a text: compared without regard to case.</summary>
    public static string Key(string? text)
    {
#pragma warning disable CA1308 // compared with SQL lower()
        return (text ?? string.Empty).ToLowerInvariant();
#pragma warning restore CA1308
    }
}
