using Kalgee.Domain.Common;

namespace Kalgee.Domain.Importing;

/// <summary>The masters that can be imported and exported; each is also its permission module.</summary>
public enum ImportEntity
{
    Categories,
    Brands,
    Units,
    Suppliers,

    /// <summary>Named by the contract; it has no definition before WB-1.4.1.</summary>
    Products,
}

public enum ImportFormat
{
    Xlsx,
    Csv,
}

public enum ImportJobStatus
{
    Validating,
    Previewed,
    Confirming,
    Completed,
    Failed,
}

/// <summary>One uploaded file of a company and what became of it (TS-015). The file itself is not kept.</summary>
public sealed class ImportJob : AuditedEntity, ITenantOwned
{
    public const int MaxFileNameLength = 255;

    public Guid CompanyId { get; set; }

    public required ImportEntity Entity { get; init; }

    public required ImportFormat Format { get; init; }

    /// <summary>Data only: never part of a path.</summary>
    public required string FileName { get; init; }

#pragma warning disable CA1819 // mapped to bytea
    public required byte[] FileSha256 { get; init; }
#pragma warning restore CA1819

    public ImportJobStatus Status { get; set; } = ImportJobStatus.Validating;

    public int TotalRows { get; set; }

    public int ValidRows { get; set; }

    public int InvalidRows { get; set; }

    public int ImportedRows { get; set; }

    public int CreatedCount { get; set; }

    public int UpdatedCount { get; set; }

    public int UnchangedCount { get; set; }

    /// <summary>The latest completed job of the entity that had the same file.</summary>
    public Guid? DuplicateOfJobId { get; init; }

    public string? ErrorCode { get; set; }

    public Guid? ConfirmedBy { get; set; }

    public DateTimeOffset? ConfirmedAt { get; set; }

    public bool ConfirmedViaImpersonation { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>The server works on it by itself: validating or confirming.</summary>
    public bool IsRunning => Status is ImportJobStatus.Validating or ImportJobStatus.Confirming;
}
