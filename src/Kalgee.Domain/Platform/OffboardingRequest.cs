using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Platform;

public enum OffboardingStatus
{
    Requested,
    Exporting,
    Exported,

    [JsonStringEnumMemberName("export-failed")]
    ExportFailed,
    Deleted,
    Cancelled,
}

/// <summary>
/// The offboarding of one company (TS-011 step 8): a platform record, kept after the company's data is deleted, so it is not
/// <see cref="ITenantOwned"/> and its audit entries are platform entries. The move to <see cref="OffboardingStatus.Deleted"/> is
/// made by the purge alone, inside its transaction.
/// </summary>
[AuditName("offboardingRequest")]
public sealed class OffboardingRequest : AuditedEntity
{
    public const int MaxReasonLength = 500;

    public required Guid CompanyId { get; init; }

    public required string Reason { get; init; }

    public required Guid RequestedBy { get; init; }

    /// <summary>The data may be deleted only after this day.</summary>
    public required DateOnly RetentionUntil { get; init; }

    public OffboardingStatus Status { get; private set; }

    [NotAudited]
    public string? ExportFileKey { get; private set; }

    public DateTimeOffset? ExportedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

#pragma warning disable CA1819 // stored as a text[] column
    /// <summary>Files of a deleted company that are still to be removed; written by the purge with the deletion.</summary>
    [NotAudited]
    public string[]? PendingFileKeys { get; private set; }
#pragma warning restore CA1819

    /// <summary>Open requests block a second one and the reactivation of the company.</summary>
    public bool IsOpen => Status is not (OffboardingStatus.Deleted or OffboardingStatus.Cancelled);

    public void StartExport() => Move(OffboardingStatus.Exporting, Status is OffboardingStatus.Requested or OffboardingStatus.Exporting);

    public void CompleteExport(string fileKey, DateTimeOffset now)
    {
        Move(OffboardingStatus.Exported, Status == OffboardingStatus.Exporting);
        ExportFileKey = fileKey;
        ExportedAt = now;
    }

    public void FailExport() => Move(OffboardingStatus.ExportFailed, Status == OffboardingStatus.Exporting);

    public void Cancel(DateTimeOffset now)
    {
        Move(OffboardingStatus.Cancelled, IsOpen);
        CancelledAt = now;
        ExportFileKey = null;
    }

    public void FilesRemoved() => PendingFileKeys = null;

    private void Move(OffboardingStatus next, bool allowed) =>
        Status = allowed ? next : throw new InvalidOperationException($"An offboarding request cannot move from {Status} to {next}.");
}
