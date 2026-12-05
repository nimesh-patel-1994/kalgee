using System.Text.Json;

using Kalgee.Application.Access;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Subscriptions;

/// <summary>The subscription of a company: actions, history and what follows for the company's status (TS-008).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin and the daily job: the subscription, history, status history and actor names of any company.")]
public sealed class SubscriptionService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly CompanyService _companies;
    private readonly PermissionService _permissions;

    private readonly InvoiceService _invoices;

    public SubscriptionService(
        IAppDbContext db, IClock clock, ICurrentUser currentUser, CompanyService companies, PermissionService permissions,
        InvoiceService invoices)
    {
        _invoices = invoices;
        _permissions = permissions;
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _companies = companies;
    }

    /// <summary>Today in the company timezone; subscription dates are calendar dates there.</summary>
    internal DateOnly TodayFor(Company company) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(company.Timezone)).DateTime);

    /// <summary>The latest subscription, or an empty answer when none was ever assigned.</summary>
    public async Task<CompanySubscriptionDto> GetAsync(Guid companyId, CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var subscription = await Latest(companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return new CompanySubscriptionDto(subscription is null ? null : await ToDtoAsync(subscription, cancellationToken));
    }

    public async Task<CompanySubscriptionDto> ApplyAsync(Guid companyId, SubscriptionActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = _currentUser.UserId ?? throw new ForbiddenException();
        var company = await _companies.FindOpenToChangeAsync(companyId, cancellationToken);
        var latest = await Latest(companyId).FirstOrDefaultAsync(cancellationToken);
        var action = request.Action;

        Subscription subscription;
        SubscriptionStatus? from = null;
        Func<CancellationToken, Task>? renewalInvoice = null;
        if (action == SubscriptionAction.Assign)
        {
            if (latest is not null && !latest.Allows(action))
            {
                throw SubscriptionExists();
            }

            subscription = await NewSubscriptionAsync(company, request, cancellationToken);
            _db.Subscriptions.Add(subscription);
        }
        else
        {
            if (latest is null || !latest.Allows(action, TodayFor(company)))
            {
                throw new BusinessRuleException(SubscriptionProblemCodes.InvalidSubscriptionAction, "This action is not possible for the subscription as it is now.");
            }

            if (request.Version is { } version)
            {
                RowVersion.Ensure(latest, version);
            }

            subscription = latest;
            from = subscription.Status;
            var nextStart = subscription.EndDate.AddDays(1);
            await ApplyToCurrentAsync(subscription, company, request, cancellationToken);
            if (action == SubscriptionAction.Renew)
            {
                // The invoice of the renewed period, saved with the renewal (TS-010 step 4).
                renewalInvoice = token => _invoices.IssueRenewalAsync(subscription, company, nextStart, token);
            }
        }

        try
        {
            await RecordAsync(subscription, company, EnumName(action), from, request.Reason.Trim(), actor, cancellationToken, renewalInvoice);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Two writes at once: the index of the current subscription decides, and the loser is told why.
            if (await _db.Subscriptions.IgnoreQueryFilters().AnyAsync(
                    s => s.CompanyId == companyId && s.Id != subscription.Id
                        && (s.Status == SubscriptionStatus.Trial || s.Status == SubscriptionStatus.Active
                            || s.Status == SubscriptionStatus.Grace || s.Status == SubscriptionStatus.Paused),
                    cancellationToken))
            {
                throw SubscriptionExists();
            }

            throw;
        }

        return await GetAsync(companyId, cancellationToken);
    }

    /// <summary>Newest first (index <c>ix_subscription_events_company_occurred</c>).</summary>
    public async Task<PageResult<SubscriptionEventDto>> ListEventsAsync(Guid companyId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        await EnsureCompanyAsync(companyId, cancellationToken);
        var events = _db.SubscriptionEvents.IgnoreQueryFilters().AsNoTracking().Where(e => e.CompanyId == companyId);
        var total = await events.LongCountAsync(cancellationToken);
        var rows = await events.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        var actorIds = rows.Where(r => r.ActorUserId != null).Select(r => r.ActorUserId!.Value).Distinct().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        var items = rows
            .Select(r =>
            {
                var details = JsonSerializer.Deserialize<EventDetails>(r.Details, JsonSerializerOptions.Web)!;
                return new SubscriptionEventDto(r.Id, r.Action, r.ToStatus, r.OccurredAt)
                {
                    FromStatus = r.FromStatus is { } status ? EnumName(status) : null,
                    Reason = r.Reason,
                    ActorName = r.ActorUserId is { } id ? names.GetValueOrDefault(id) : null,
                    PlanName = details.PlanName,
                    EndDate = details.EndDate,
                };
            })
            .ToList();
        return PageResult<SubscriptionEventDto>.From(items, request, total);
    }

    /// <summary>
    /// The company status that follows from the latest subscription as of today (the daily job may not have run yet), or null
    /// when there is none; a paused one means active. Refuses when it has ended. Nothing is saved.
    /// </summary>
    internal async Task<CompanyStatus?> StatusOnReactivationAsync(Company company, CancellationToken cancellationToken)
    {
        var latest = await Latest(company.Id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (latest is null)
        {
            return null;
        }

        latest.Advance(TodayFor(company));
        return latest.Status is SubscriptionStatus.Expired or SubscriptionStatus.Cancelled
            ? throw new BusinessRuleException(CompanyProblemCodes.InvalidStatusTransition, "The subscription has ended; renew or assign first.")
            : CompanyStatusFor(latest.Status) ?? CompanyStatus.Active;
    }

    /// <summary>
    /// Saves a changed subscription with its history row, the company status that follows from it and the audit trail, all
    /// together; a suspension also ends every session of the company's users. <paramref name="alsoInTransaction"/> runs after the
    /// save and commits or fails with it.
    /// </summary>
    internal async Task RecordAsync(
        Subscription subscription, Company company, string action, SubscriptionStatus? from, string reason, Guid? actor,
        CancellationToken cancellationToken, Func<CancellationToken, Task>? alsoInTransaction = null)
    {
        var now = _clock.UtcNow;
        var planName = await _db.Plans.Where(p => p.Id == subscription.PlanId).Select(p => p.Name).FirstAsync(cancellationToken);
        _db.SubscriptionEvents.Add(new SubscriptionEvent
        {
            CompanyId = company.Id,
            SubscriptionId = subscription.Id,
            Action = action,
            FromStatus = from,
            ToStatus = subscription.Status,
            Details = JsonSerializer.Serialize(
                new EventDetails(subscription.PlanId, planName, EnumName(subscription.Cycle), subscription.Price, subscription.EndDate),
                JsonSerializerOptions.Web),
            Reason = reason,
            ActorUserId = actor,
            OccurredAt = now,
        });

        var suspended = false;
        if (CompanyStatusFor(subscription.Status) is { } target)
        {
            var before = company.Status;
            var suspension = before == CompanyStatus.Suspended
                ? await SuspensionSourceAsync(company.Id, cancellationToken)
                : (StatusChangeSource?)null;
            if (company.TryFollowSubscription(target, suspension))
            {
                _db.CompanyStatusHistory.Add(new CompanyStatusChange
                {
                    CompanyId = company.Id,
                    FromStatus = before,
                    ToStatus = target,
                    Reason = reason,
                    ChangedBy = actor,
                    ChangedAt = now,
                    Source = StatusChangeSource.Subscription,
                });
                suspended = target == CompanyStatus.Suspended;
            }
        }

        if (suspended)
        {
            await _companies.SaveAndEndSessionsAsync(company.Id, UserSession.ReasonCompanySuspended, cancellationToken, alsoInTransaction);
        }
        else
        {
            // The plan decides which modules are enabled, so cached permissions of the company are out of date.
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            if (alsoInTransaction is not null)
            {
                await alsoInTransaction(cancellationToken);
            }

            await _permissions.BumpVersionAsync([company.Id], cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    /// <summary>TS-008 step 5; a paused subscription leaves the company as it is.</summary>
    private static CompanyStatus? CompanyStatusFor(SubscriptionStatus status) => status switch
    {
        SubscriptionStatus.Trial => CompanyStatus.Trial,
        SubscriptionStatus.Active => CompanyStatus.Active,
        SubscriptionStatus.Grace => CompanyStatus.Expired,
        SubscriptionStatus.Expired or SubscriptionStatus.Cancelled => CompanyStatus.Suspended,
        _ => null,
    };

    /// <summary>The contract's spelling of an enum member.</summary>
    private static string EnumName<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static ConflictException SubscriptionExists() =>
        new(SubscriptionProblemCodes.SubscriptionExists, "The company already has a current subscription.");

    private async Task<Subscription> NewSubscriptionAsync(Company company, SubscriptionActionRequest request, CancellationToken cancellationToken)
    {
        var plan = await AssignablePlanAsync(request.PlanId!.Value, cancellationToken);
        var cycle = OfferedCycle(plan, request.Cycle!.Value);
        var today = TodayFor(company);
        if (request.StartDate > today)
        {
            throw new ValidationFailedException("startDate", "The start date cannot be after today.");
        }

        var subscription = Subscription.Assign(company.Id, plan.Id, cycle.Cycle, cycle.TrialDays, cycle.Terms, request.StartDate ?? today);
        return subscription.EndDate < today
            ? throw new ValidationFailedException("startDate", "A subscription starting then would already be over.")
            : subscription;
    }

    private async Task ApplyToCurrentAsync(Subscription subscription, Company company, SubscriptionActionRequest request, CancellationToken cancellationToken)
    {
        var today = TodayFor(company);
        switch (request.Action)
        {
            case SubscriptionAction.Upgrade or SubscriptionAction.Downgrade:
                var plan = await AssignablePlanAsync(request.PlanId!.Value, cancellationToken);
                var cycle = OfferedCycle(plan, request.Cycle ?? subscription.Cycle);
                subscription.ChangePlan(request.Action, plan.Id, cycle.Cycle, cycle.Terms);
                break;
            case SubscriptionAction.Renew:
                var renewed = await _db.Plans.AsNoTracking().Include(p => p.Cycles).FirstAsync(p => p.Id == subscription.PlanId, cancellationToken);
                subscription.Renew(renewed.Find(subscription.Cycle)?.Terms, today);
                break;
            case SubscriptionAction.Pause:
                subscription.Pause(today);
                break;
            case SubscriptionAction.Resume:
                subscription.Resume(today);
                break;
            case SubscriptionAction.Cancel:
                subscription.Cancel(today);
                break;
            default:
                throw new InvalidOperationException($"Unknown action {request.Action}.");
        }
    }

    private async Task<Plan> AssignablePlanAsync(Guid planId, CancellationToken cancellationToken)
    {
        var plan = await _db.Plans.AsNoTracking().Include(p => p.Cycles).FirstOrDefaultAsync(p => p.Id == planId, cancellationToken)
            ?? throw new NotFoundException();
        return plan.ArchivedAt is null
            ? plan
            : throw new BusinessRuleException(SubscriptionProblemCodes.PlanArchived, "An archived plan cannot be assigned.");
    }

    private static PlanCycle OfferedCycle(Plan plan, BillingCycle cycle) =>
        plan.Find(cycle) ?? throw new ValidationFailedException("cycle", "The plan does not offer this billing cycle.");

    /// <summary>A soft-deleted company can still be read.</summary>
    private async Task EnsureCompanyAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (!await _db.Companies.AnyAsync(c => c.Id == companyId, cancellationToken))
        {
            throw new NotFoundException();
        }
    }

    /// <summary>
    /// Newest first (index <c>ix_subscriptions_company_created</c>). The first one is the current subscription when there is
    /// one, because a new one is only assigned after the last one ended.
    /// </summary>
    private IQueryable<Subscription> Latest(Guid companyId) => _db.Subscriptions.IgnoreQueryFilters()
        .Where(s => s.CompanyId == companyId)
        .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id);

    /// <summary>Who suspended the company; a suspension without a history row counts as manual.</summary>
    internal async Task<StatusChangeSource> SuspensionSourceAsync(Guid companyId, CancellationToken cancellationToken) =>
        await _db.CompanyStatusHistory.IgnoreQueryFilters()
            .Where(h => h.CompanyId == companyId && h.ToStatus == CompanyStatus.Suspended)
            .OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id)
            .Select(h => (StatusChangeSource?)h.Source)
            .FirstOrDefaultAsync(cancellationToken)
            ?? StatusChangeSource.Manual;

    private async Task<SubscriptionDto> ToDtoAsync(Subscription s, CancellationToken cancellationToken)
    {
        var plan = await _db.Plans.AsNoTracking().Where(p => p.Id == s.PlanId).Select(p => new { p.Name, p.PlanType }).FirstAsync(cancellationToken);
        var limits = new SubscriptionLimitsDto(s.Ecommerce, s.Modules)
        {
            MaxStaff = s.MaxStaff,
            MaxProducts = s.MaxProducts,
            MaxOrdersPerMonth = s.MaxOrdersPerMonth,
            ApiRequestsPerMinute = s.ApiRequestsPerMinute,
        };
        return new SubscriptionDto(
            s.Id, s.PlanId, plan.Name, plan.PlanType, s.Cycle, s.Status, s.StartDate, s.EndDate, s.GraceDays, s.Price, limits, s.CancelAtEnd, s.Version)
        {
            PausedOn = s.PausedOn,
        };
    }

    /// <summary>The <c>details</c> of a history row.</summary>
    private sealed record EventDetails(Guid PlanId, string PlanName, string Cycle, decimal Price, DateOnly EndDate);
}
