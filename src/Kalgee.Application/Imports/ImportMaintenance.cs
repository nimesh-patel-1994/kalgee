using Kalgee.Application.Common;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Imports;

/// <summary>Whose scope a running job is processed in: the uploader's for validation, the confirmer's for confirm.</summary>
public sealed record ImportJobOwner(Guid CompanyId, Guid? UserId, RoleKind? RoleKind, bool ViaImpersonation);

/// <summary>The few reads and the delete of import jobs across all companies: they run without a signed-in user.</summary>
[AllowCrossTenantQuery("The worker and the clean-up have no tenant: they find jobs by status, age or id and then work in the job's company.")]
public sealed class ImportMaintenance
{
    private readonly IAppDbContext _db;

    public ImportMaintenance(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>Jobs that were running when the process stopped, oldest first.</summary>
    public async Task<IReadOnlyList<Guid>> ListRunningAsync(CancellationToken cancellationToken) =>
        await _db.ImportJobs.IgnoreQueryFilters()
            .Where(j => j.Status == ImportJobStatus.Validating || j.Status == ImportJobStatus.Confirming)
            .OrderBy(j => j.UpdatedAt)
            .Select(j => j.Id)
            .ToListAsync(cancellationToken);

    /// <returns>Null when the job is gone or not running.</returns>
    public async Task<ImportJobOwner?> FindOwnerAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await _db.ImportJobs.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not { IsRunning: true })
        {
            return null;
        }

        var confirming = job.Status == ImportJobStatus.Confirming;
        var userId = confirming ? job.ConfirmedBy : job.CreatedBy;
        var role = await _db.Users.IgnoreQueryFilters()
            .Where(u => u.Id == userId)
            .Select(u => (RoleKind?)u.RoleKind)
            .FirstOrDefaultAsync(cancellationToken);
        // A Super Admin only works inside a company through 'login as'.
        return new ImportJobOwner(job.CompanyId, userId, role, confirming ? job.ConfirmedViaImpersonation : role == RoleKind.SuperAdmin);
    }

    public async Task<IReadOnlyList<Guid>> ListOlderThanAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        await _db.ImportJobs.IgnoreQueryFilters().Where(j => j.CreatedAt < before).OrderBy(j => j.CreatedAt).Select(j => j.Id).ToListAsync(cancellationToken);

    /// <summary>The rows go with the job (cascade).</summary>
    public async Task<bool> DeleteOlderThanAsync(Guid jobId, DateTimeOffset before, CancellationToken cancellationToken) =>
        await _db.ImportJobs.IgnoreQueryFilters().Where(j => j.Id == jobId && j.CreatedAt < before).ExecuteDeleteAsync(cancellationToken) > 0;
}
