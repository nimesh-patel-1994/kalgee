using Kalgee.Application.Audit;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;
using Kalgee.Application.Files;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform.Offboarding;

/// <summary>Start, list, download and cancel of a company's offboarding (TS-011 step 8, SEC-BE-015).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: the offboarding of any company.")]
public sealed class OffboardingService
{
    public const int DefaultRetentionDays = 90;

    private const int CancelAttempts = 3;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly CompanyService _companies;
    private readonly PlatformSettingsService _settings;
    private readonly IFileStorage _storage;
    private readonly IAuditWriter _audit;

    public OffboardingService(
        IAppDbContext db, IClock clock, ICurrentUser currentUser, CompanyService companies, PlatformSettingsService settings,
        IFileStorage storage, IAuditWriter audit)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _companies = companies;
        _settings = settings;
        _storage = storage;
        _audit = audit;
    }

    /// <summary>
    /// Suspends the company, ends its sessions ('login as' too) and asks for the export. A soft-deleted company can be offboarded.
    /// </summary>
    public async Task<OffboardingRequestDto> StartAsync(Guid companyId, OffboardingStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requestedBy = _currentUser.UserId ?? throw new ForbiddenException();
        var company = await _db.Companies.FirstOrDefaultAsync(c => c.Id == companyId && c.PurgedAt == null, cancellationToken)
            ?? throw new NotFoundException();
        if (!string.Equals(request.ConfirmName, company.Name, StringComparison.Ordinal))
        {
            throw new BusinessRuleException(OffboardingProblemCodes.NameMismatch, "Type the company name exactly as it is shown.");
        }

        await ThrowIfOpenAsync(companyId, cancellationToken);
        var now = _clock.UtcNow;
        var days = request.RetentionDays ?? await _settings.FindRetentionDaysAsync(cancellationToken) ?? DefaultRetentionDays;
        var offboarding = new OffboardingRequest
        {
            CompanyId = companyId,
            Reason = request.Reason.Trim(),
            RequestedBy = requestedBy,
            RetentionUntil = PlatformCalendar.DateOf(now).AddDays(days),
        };
        var from = company.Status;
        company.SuspendForOffboarding();
        // Written even when the status stays, so a reactivation or renewal racing past this one fails on the row version.
        _db.Entry(company).Property(c => c.Status).IsModified = true;
        _db.OffboardingRequests.Add(offboarding);
        _db.CompanyStatusHistory.Add(new CompanyStatusChange
        {
            CompanyId = companyId,
            FromStatus = from,
            ToStatus = CompanyStatus.Suspended,
            Reason = offboarding.Reason,
            ChangedBy = requestedBy,
            ChangedAt = now,
            Source = StatusChangeSource.Offboarding,
        });
        try
        {
            // A 'login as' session opened earlier must not go on writing into a company that is being offboarded.
            await _companies.SaveAndEndSessionsAsync(companyId, UserSession.ReasonCompanySuspended, cancellationToken, endLoginAs: true);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique index is the real guard against a second open request.
            await ThrowIfOpenAsync(companyId, cancellationToken);
            throw;
        }

        return ToDto(offboarding, company.Name);
    }

    /// <summary>Newest first.</summary>
    public async Task<PageResult<OffboardingRequestDto>> ListAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.OffboardingRequests.LongCountAsync(cancellationToken);
        var rows = await _db.OffboardingRequests.AsNoTracking()
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .Select(o => new { Request = o, CompanyName = _db.Companies.Where(c => c.Id == o.CompanyId).Select(c => c.Name).First() })
            .ToListAsync(cancellationToken);
        return PageResult<OffboardingRequestDto>.From([.. rows.Select(r => ToDto(r.Request, r.CompanyName))], request, total);
    }

    /// <summary>The export zip. Every download is recorded before the file is handed out.</summary>
    public async Task<FileContent> DownloadAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var offboarding = await _db.OffboardingRequests.AsNoTracking().FirstOrDefaultAsync(o => o.Id == requestId, cancellationToken)
            ?? throw new NotFoundException();
        if (offboarding is not { Status: OffboardingStatus.Exported, ExportFileKey: { } key })
        {
            throw NotReady();
        }

        var content = _storage.OpenRead(key) ?? throw NotReady();
        try
        {
            // No company on the entry: it is the platform's record and stays when the company's data is deleted.
            await _audit.WriteAsync(
                new SecurityEvent("offboarding-export-download", offboarding.Id, null)
                {
                    EntityType = "offboardingRequest",
                    Target = $"company {offboarding.CompanyId}",
                },
                cancellationToken);
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }

        return new FileContent(content, "application/zip", $"offboarding-{requestId:N}.zip");

        static BusinessRuleException NotReady() =>
            new(OffboardingProblemCodes.ExportNotReady, "There is no export to download for this request.");
    }

    /// <summary>Possible until the deletion; the export is removed and the company stays suspended until it is reactivated.</summary>
    public async Task<OffboardingRequestDto> CancelAsync(Guid requestId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var offboarding = await _db.OffboardingRequests.FirstOrDefaultAsync(o => o.Id == requestId, cancellationToken)
                ?? throw new NotFoundException();
            if (!offboarding.IsOpen)
            {
                throw new BusinessRuleException(OffboardingProblemCodes.NotOpen, "The request is already cancelled or deleted.");
            }

            offboarding.Cancel(_clock.UtcNow);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < CancelAttempts)
            {
                // The export job or the deletion changed the request meanwhile: look again.
                _db.ChangeTracker.Clear();
                continue;
            }

            _storage.Delete(OffboardingFiles.ExportKey(requestId));
            var name = await _db.Companies.Where(c => c.Id == offboarding.CompanyId).Select(c => c.Name).FirstAsync(cancellationToken);
            return ToDto(offboarding, name);
        }
    }

    private static OffboardingRequestDto ToDto(OffboardingRequest request, string companyName) =>
        new(request.Id, request.CompanyId, companyName, request.Status, request.RetentionUntil, request.CreatedAt)
        {
            Reason = request.Reason,
            ExportedAt = request.ExportedAt,
            DeletedAt = request.DeletedAt,
        };

    private async Task ThrowIfOpenAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (await _db.OffboardingRequests.AsNoTracking().AnyAsync(
                o => o.CompanyId == companyId && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled,
                cancellationToken))
        {
            throw new ConflictException(OffboardingProblemCodes.Open, "This company already has an open offboarding request.");
        }
    }
}
