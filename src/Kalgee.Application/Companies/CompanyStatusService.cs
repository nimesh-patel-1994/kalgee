using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

/// <summary>Suspend and reactivate with a history row and the audit trail (TS-005 step 5).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: the status history of any company and the names of who changed it.")]
public sealed class CompanyStatusService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly CompanyService _companies;

    public CompanyStatusService(IAppDbContext db, IClock clock, ICurrentUser currentUser, CompanyService companies)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _companies = companies;
    }

    public async Task<CompanyDto> ChangeAsync(Guid companyId, CompanyStatusChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var changedBy = _currentUser.UserId ?? throw new ForbiddenException();
        var company = await _companies.FindChangeableAsync(companyId, cancellationToken);
        if (request.Version is { } version)
        {
            RowVersion.Ensure(company, version);
        }

        var from = company.Status;
        var suspend = request.Action == CompanyStatusAction.Suspend;
        var changed = suspend ? company.TrySuspend() : company.TryReactivate(await StatusBeforeSuspensionAsync(companyId, cancellationToken));
        if (!changed)
        {
            throw new BusinessRuleException(
                CompanyProblemCodes.InvalidStatusTransition,
                suspend ? "The company is already suspended." : "Only a suspended company can be reactivated.");
        }

        _db.CompanyStatusHistory.Add(new CompanyStatusChange
        {
            CompanyId = companyId,
            FromStatus = from,
            ToStatus = company.Status,
            Reason = request.Reason.Trim(),
            ChangedBy = changedBy,
            ChangedAt = _clock.UtcNow,
        });
        if (suspend)
        {
            await _companies.SaveAndEndSessionsAsync(companyId, UserSession.ReasonCompanySuspended, cancellationToken);
        }
        else
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return await _companies.GetAsync(companyId, cancellationToken);
    }

    /// <summary>Newest first (index <c>ix_company_status_history_company_changed</c>).</summary>
    public async Task<PageResult<CompanyStatusHistoryEntryDto>> ListHistoryAsync(Guid companyId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        if (!await _db.Companies.AnyAsync(c => c.Id == companyId, cancellationToken))
        {
            throw new NotFoundException();
        }

        var history = _db.CompanyStatusHistory.IgnoreQueryFilters().AsNoTracking().Where(h => h.CompanyId == companyId);
        var total = await history.LongCountAsync(cancellationToken);
        var rows = await history.OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        var actorIds = rows.Select(r => r.ChangedBy).Distinct().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        var items = rows
            .Select(r => new CompanyStatusHistoryEntryDto(r.Id, r.ToStatus.ToDto(), r.Reason, r.ChangedAt)
            {
                FromStatus = r.FromStatus?.ToDto(),
                ChangedBy = r.ChangedBy,
                ChangedByName = names.GetValueOrDefault(r.ChangedBy),
            })
            .ToList();
        return PageResult<CompanyStatusHistoryEntryDto>.From(items, request, total);
    }

    private async Task<CompanyStatus> StatusBeforeSuspensionAsync(Guid companyId, CancellationToken cancellationToken) =>
        await _db.CompanyStatusHistory.IgnoreQueryFilters()
            .Where(h => h.CompanyId == companyId && h.ToStatus == CompanyStatus.Suspended)
            .OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id)
            .Select(h => h.FromStatus)
            .FirstOrDefaultAsync(cancellationToken)
            // A suspension without a history row (written outside this service) goes back to active.
            ?? CompanyStatus.Active;
}
