using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Platform;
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

    private readonly SubscriptionService _subscriptions;

    public CompanyStatusService(
        IAppDbContext db, IClock clock, ICurrentUser currentUser, CompanyService companies, SubscriptionService subscriptions)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _companies = companies;
        _subscriptions = subscriptions;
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

        if (request.Action == CompanyStatusAction.Reactivate && await _db.OffboardingRequests.AnyAsync(
                o => o.CompanyId == companyId && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled,
                cancellationToken))
        {
            throw new BusinessRuleException(
                CompanyProblemCodes.InvalidStatusTransition, "The company is being offboarded. Cancel the offboarding first.");
        }

        var from = company.Status;
        var suspend = request.Action == CompanyStatusAction.Suspend;
        var changed = suspend
            ? company.TrySuspend(from == CompanyStatus.Suspended ? await _subscriptions.SuspensionSourceAsync(companyId, cancellationToken) : null)
            : company.TryReactivate(await StatusAfterSuspensionAsync(company, cancellationToken));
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
            // Written even when the status stays, so a renewal racing past this suspension fails on the row version.
            _db.Entry(company).Property(c => c.Status).IsModified = true;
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
        var actorIds = rows.Where(r => r.ChangedBy != null).Select(r => r.ChangedBy!.Value).Distinct().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        var items = rows
            .Select(r => new CompanyStatusHistoryEntryDto(r.Id, r.ToStatus.ToDto(), r.Reason, r.ChangedAt)
            {
                FromStatus = r.FromStatus?.ToDto(),
                ChangedBy = r.ChangedBy,
                ChangedByName = r.ChangedBy is { } actor ? names.GetValueOrDefault(actor) : null,
            })
            .ToList();
        return PageResult<CompanyStatusHistoryEntryDto>.From(items, request, total);
    }

    /// <summary>What the subscription says; without one, the status held before the suspension.</summary>
    private async Task<CompanyStatus> StatusAfterSuspensionAsync(Company company, CancellationToken cancellationToken) =>
        // A company that is not suspended is refused for that, whatever its subscription says.
        (company.Status == CompanyStatus.Suspended ? await _subscriptions.StatusOnReactivationAsync(company, cancellationToken) : null)
        ?? await StatusBeforeSuspensionAsync(company.Id, cancellationToken);

    private async Task<CompanyStatus> StatusBeforeSuspensionAsync(Guid companyId, CancellationToken cancellationToken) =>
        await _db.CompanyStatusHistory.IgnoreQueryFilters()
            .Where(h => h.CompanyId == companyId && h.ToStatus == CompanyStatus.Suspended && h.FromStatus != CompanyStatus.Suspended)
            .OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id)
            .Select(h => h.FromStatus)
            .FirstOrDefaultAsync(cancellationToken)
            // A suspension without a history row (written outside this service) goes back to active.
            ?? CompanyStatus.Active;
}
