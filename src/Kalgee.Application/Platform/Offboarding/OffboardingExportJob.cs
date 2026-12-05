using Kalgee.Application.Common;
using Kalgee.Application.Files;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform.Offboarding;

/// <summary>
/// Writes the export of every request that waits for one (TS-011 step 8). A request left in <c>exporting</c> by a stopped process
/// is done again; a failed one stays failed until it is cancelled and started again.
/// </summary>
public sealed class OffboardingExportJob : IScheduledJob
{
    public const string JobName = "offboarding-export";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICompanyExportReader _reader;
    private readonly IFileStorage _storage;

    public OffboardingExportJob(IAppDbContext db, IClock clock, ICompanyExportReader reader, IFileStorage storage)
    {
        _db = db;
        _clock = clock;
        _reader = reader;
        _storage = storage;
    }

    public string Name => JobName;

    public async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken) =>
        await _db.OffboardingRequests
            .Where(o => o.Status == OffboardingStatus.Requested || o.Status == OffboardingStatus.Exporting)
            .OrderBy(o => o.CreatedAt).ThenBy(o => o.Id)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await _db.OffboardingRequests.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (request is not { Status: OffboardingStatus.Requested or OffboardingStatus.Exporting })
        {
            return false;
        }

        request.StartExport();
        await _db.SaveChangesAsync(cancellationToken);
        var key = OffboardingFiles.ExportKey(id);
        try
        {
            // shortcut(BE-034): the zip is built in memory in the API process; stream it to storage before any PH-2 tenant table joins CompanyExportReader.Tables.
            var data = await _reader.ReadAsync(request.CompanyId, cancellationToken);
            var zip = await ExportArchive.BuildAsync(data, _storage.OpenRead, cancellationToken);
            _storage.Delete(key);
            await _storage.SaveAsync(key, zip, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _storage.Delete(key);
            request.FailExport();
            // A request cancelled meanwhile fails this save on its row version and stays cancelled.
            await _db.SaveChangesAsync(cancellationToken);
            throw;
        }

        request.CompleteExport(key, _clock.UtcNow);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Cancelled while the zip was written: nothing of the company is left behind.
            _storage.Delete(key);
            return false;
        }

        return true;
    }
}
