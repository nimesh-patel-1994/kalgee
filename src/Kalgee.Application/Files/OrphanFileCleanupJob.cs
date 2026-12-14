using Kalgee.Application.Common;
using Kalgee.Domain.Files;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Files;

/// <summary>
/// Removes the files older than a day that no user photo, company logo, product image or label refers to, the row first and then
/// the content (REQ-126, SEC-BE-013, TS-020 WB-1.4.4). A new reference to a file must be added to <see cref="Orphans"/>; until
/// then its foreign key refuses the delete.
/// </summary>
[AllowCrossTenantQuery("Daily job: finds unreferenced files of every company and the platform; each is removed in its own company's scope.")]
public sealed class OrphanFileCleanupJob : IScheduledJob
{
    public const string JobName = "orphan-file-cleanup";

    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IFileStorage _storage;

    public OrphanFileCleanupJob(IAppDbContext db, RequestContext request, IClock clock, IFileStorage storage)
    {
        _db = db;
        _request = request;
        _clock = clock;
        _storage = storage;
    }

    public string Name => JobName;

    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken) =>
        await Orphans().Select(f => f.Id).ToListAsync(cancellationToken);

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        // Asked again: the file may have been put to use since it was listed.
        var file = await Orphans().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (file is null)
        {
            return false;
        }

        _request.CompanyId = file.CompanyId;
        _db.Files.Remove(file);
        await _db.SaveChangesAsync(cancellationToken);

        // After the commit: a row without content would be worse than content without a row.
        // shortcut(BE-070): a delete that fails here (the file held open) leaves the content behind and is not retried.
        _storage.Delete(file.StorageKey);
        foreach (var key in ImageRenditionService.RenditionKeys(file.StorageKey))
        {
            _storage.Delete(key);
        }

        return true;
    }

    private IQueryable<StoredFile> Orphans()
    {
        var before = _clock.UtcNow - MinimumAge;
        return _db.Files.IgnoreQueryFilters().Where(f => f.CreatedAt < before
            && !_db.Users.IgnoreQueryFilters().Any(u => u.PhotoFileId == f.Id)
            && !_db.Companies.IgnoreQueryFilters().Any(c => c.LogoFileId == f.Id)
            && !_db.ProductImages.IgnoreQueryFilters().Any(i => i.FileId == f.Id)
            && !_db.GoodsReceiptPhotos.IgnoreQueryFilters().Any(p => p.FileId == f.Id)
            && !_db.PurchaseBills.IgnoreQueryFilters().Any(b => b.AttachmentFileId == f.Id)
            && !_db.Labels.IgnoreQueryFilters().Any(l => l.DesignFileId == f.Id));
    }
}
