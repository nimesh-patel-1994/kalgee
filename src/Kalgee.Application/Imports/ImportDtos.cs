using FluentValidation;

using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Importing;

namespace Kalgee.Application.Imports;

// Shapes of the import and export operations in docs/api-contract.yaml.

public static class ImportProblemCodes
{
    // Refusals of an upload, a job or an export.
    public const string TemplateMismatch = "template-mismatch";
    public const string ImportEmpty = "import-empty";
    public const string ImportTooManyRows = "import-too-many-rows";
    public const string FileUnreadable = "file-unreadable";
    public const string ImportNotEditable = "import-not-editable";
    public const string ImportNotReady = "import-not-ready";
    public const string ImportHasNoValidRows = "import-has-no-valid-rows";
    public const string ExportTooLarge = "export-too-large";

    // Errors of a row, beside the codes of the master services.
    public const string Required = "required";
    public const string InvalidValue = "invalid-value";
    public const string InvalidGstin = "invalid-gstin";
    public const string UnknownUnit = "unknown-unit";
    public const string DuplicateInFile = "duplicate-in-file";
    public const string FormulaNotAllowed = "formula-not-allowed";
    public const string ValueTooLong = "value-too-long";

    // Why a job failed or went back to the preview.
    public const string RowsChanged = "rows-changed";
    public const string ValidationError = "validation-error";
    public const string ConfirmError = "confirm-error";
}

public static class ImportLimits
{
    public const int MaxFileBytes = 5 * 1024 * 1024;

    public const int MaxRows = 5000;

    public const int MaxCellLength = 1000;

    /// <summary>Further right than any template; a file that goes beyond is not a filled template.</summary>
    public const int MaxColumns = 100;

    public const int MaxFixedValues = 30;

    public const int MaxExportRows = 50_000;

    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
}

/// <summary>Contract schema <c>ImportColumn</c>.</summary>
public sealed record ImportColumnDto(string Key, string Header, bool Required)
{
    public string? Description { get; init; }
}

/// <summary>Contract schema <c>ImportJob</c>.</summary>
public sealed record ImportJobDto(
    Guid Id,
    ImportEntity Entity,
    ImportJobStatus Status,
    ImportFormat Format,
    string FileName,
    int TotalRows,
    int ValidRows,
    int InvalidRows,
    int ImportedRows,
    int CreatedCount,
    int UpdatedCount,
    int UnchangedCount,
    IReadOnlyList<ImportColumnDto> Columns,
    DateTimeOffset CreatedAt,
    long Version)
{
    public Guid? DuplicateOfJobId { get; init; }

    public string? ErrorCode { get; init; }

    public string? CreatedByName { get; init; }

    public DateTimeOffset? ConfirmedAt { get; init; }

    public string? ConfirmedByName { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }
}

/// <summary>Contract schema <c>ImportRowError</c>; also how the errors of a row are stored.</summary>
public sealed record ImportRowErrorDto(string Code, string Message)
{
    /// <summary>Column key; null for an error of the whole row.</summary>
    public string? Column { get; init; }
}

/// <summary>Contract schema <c>ImportRow</c>.</summary>
public sealed record ImportRowDto(
    Guid Id,
    int RowNumber,
    ImportRowStatus Status,
    IReadOnlyDictionary<string, string?> Values,
    IReadOnlyList<ImportRowErrorDto> Errors,
    long Version)
{
    public ImportRowAction? Action { get; init; }
}

/// <summary>Contract schema <c>ImportRowFix</c>.</summary>
public sealed record ImportRowFixRequest
{
    public required Dictionary<string, string?> Values { get; init; }

    public required long Version { get; init; }
}

public sealed class ImportRowFixRequestValidator : AbstractValidator<ImportRowFixRequest>
{
    public ImportRowFixRequestValidator()
    {
        RuleFor(r => r.Values).NotNull();
        RuleFor(r => r.Values)
            .Must(values => values.Count <= ImportLimits.MaxFixedValues)
            .WithMessage($"Send at most {ImportLimits.MaxFixedValues} values.")
            .Must(values => values.Values.All(v => v is null || v.Length <= ImportLimits.MaxCellLength))
            .WithMessage($"A value has at most {ImportLimits.MaxCellLength} characters.")
            .When(r => r.Values is not null);
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public static class ImportFormats
{
    /// <summary>The <c>format</c> query of a download; xlsx when left out.</summary>
    public static ImportFormat Parse(string? format) => format switch
    {
        null or "" or "xlsx" => ImportFormat.Xlsx,
        "csv" => ImportFormat.Csv,
        _ => throw new ValidationFailedException("format", "format is xlsx or csv."),
    };

    public static string Extension(ImportFormat format) => format == ImportFormat.Csv ? "csv" : "xlsx";

    public static string ContentType(ImportFormat format) =>
        format == ImportFormat.Csv ? "text/csv" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}
