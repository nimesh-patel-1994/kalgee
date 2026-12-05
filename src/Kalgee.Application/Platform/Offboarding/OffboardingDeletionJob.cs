using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Files;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform.Offboarding;

/// <summary>
/// Deletes the data of a company in one transaction, under the purge database role (SEC-BE-015). It checks again, with the row
/// locked, that the request is exported and that <c>today</c> is after its retention date.
/// </summary>
public interface ICompanyPurger
{
    /// <returns>False when the request is not due; nothing is changed then.</returns>
    Task<bool> PurgeAsync(Guid requestId, DateOnly today, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>
/// The retention job (TS-011 step 8): purges the exported requests whose retention date has passed, then removes their files. The
/// files still to be removed are recorded with the deletion, so a failed removal is tried again by the next run.
/// </summary>
public sealed class OffboardingDeletionJob : IScheduledJob
{
    public const string JobName = "offboarding-deletion";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICompanyPurger _purger;
    private readonly IFileStorage _storage;
    private readonly IAuditWriter _audit;

    public OffboardingDeletionJob(IAppDbContext db, IClock clock, ICompanyPurger purger, IFileStorage storage, IAuditWriter audit)
    {
        _db = db;
        _clock = clock;
        _purger = purger;
        _storage = storage;
        _audit = audit;
    }

    public string Name => JobName;

    /// <summary>Index <c>ix_offboarding_status_retention</c>.</summary>
    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken)
    {
        var today = PlatformCalendar.DateOf(_clock.UtcNow);
        return await _db.OffboardingRequests
            .Where(o => (o.Status == OffboardingStatus.Exported && o.RetentionUntil < today)
                || (o.Status == OffboardingStatus.Deleted && o.PendingFileKeys != null))
            .OrderBy(o => o.RetentionUntil).ThenBy(o => o.Id)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var purged = await _purger.PurgeAsync(id, PlatformCalendar.DateOf(now), now, cancellationToken);
        var request = await _db.OffboardingRequests.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (request is not { Status: OffboardingStatus.Deleted, PendingFileKeys: { } keys })
        {
            return purged;
        }

        foreach (var key in keys)
        {
            _storage.Delete(key);
        }

        request.FilesRemoved();
        // Saved together with the audit entry, which has no company and so stays.
        await _audit.WriteAsync(
            new SecurityEvent("offboarding-delete", request.Id, null)
            {
                EntityType = "offboardingRequest",
                Target = $"company {request.CompanyId}",
            },
            cancellationToken);
        return true;
    }
}
