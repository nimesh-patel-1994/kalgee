using Kalgee.Application.Common;

namespace Kalgee.Application.Imports;

/// <summary>Deletes import jobs and their rows 30 days after the upload (TS-015 step 9, OQ-33).</summary>
public sealed class ImportCleanupJob : IScheduledJob
{
    public const string JobName = "import-cleanup";

    private readonly ImportMaintenance _imports;
    private readonly IClock _clock;

    public ImportCleanupJob(ImportMaintenance imports, IClock clock)
    {
        _imports = imports;
        _clock = clock;
    }

    public string Name => JobName;

    public Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken) =>
        _imports.ListOlderThanAsync(_clock.UtcNow - ImportLimits.Retention, cancellationToken);

    public Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken) =>
        _imports.DeleteOlderThanAsync(id, _clock.UtcNow - ImportLimits.Retention, cancellationToken);
}
