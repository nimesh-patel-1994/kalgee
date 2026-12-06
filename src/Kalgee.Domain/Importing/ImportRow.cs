using Kalgee.Domain.Common;

namespace Kalgee.Domain.Importing;

public enum ImportRowStatus
{
    Pending,
    Valid,
    Invalid,
    Imported,
    Skipped,
}

public enum ImportRowAction
{
    Create,
    Update,
    Unchanged,
}

/// <summary>Staging data of one line of an uploaded file; not audited, the job and the records it writes are (TS-015).</summary>
public sealed class ImportRow : Entity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public required Guid ImportJobId { get; init; }

    /// <summary>The line in the file; the header is line 1.</summary>
    public required int RowNumber { get; init; }

    public ImportRowStatus Status { get; set; } = ImportRowStatus.Pending;

    public ImportRowAction? Action { get; set; }

    /// <summary>What makes two rows, or a row and a record, the same.</summary>
    public string? NaturalKey { get; set; }

    /// <summary>JSON: column key to the text read from the file.</summary>
    public required string Values { get; set; }

    /// <summary>JSON list of column, code and message.</summary>
    public string? Errors { get; set; }

    /// <summary>The record the row changes or became.</summary>
    public Guid? TargetId { get; set; }
}
