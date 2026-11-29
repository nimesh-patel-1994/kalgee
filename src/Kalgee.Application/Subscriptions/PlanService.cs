using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Subscriptions;

public static class SubscriptionProblemCodes
{
    public const string PlanNameTaken = "plan-name-taken";
    public const string EcommerceNotInPlanType = "ecommerce-not-in-plan-type";
    public const string PlanArchived = "plan-archived";
    public const string SubscriptionExists = "subscription-exists";
    public const string InvalidSubscriptionAction = "invalid-subscription-action";
}

/// <summary>Plans and their cycles, as the Super Admin manages them (TS-008 step 1).</summary>
public sealed class PlanService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public PlanService(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    /// <summary>By name. A platform list of a few rows.</summary>
    public async Task<PageResult<PlanDto>> ListAsync(PlanListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var plans = _db.Plans.AsNoTracking();
        if (query.IncludeArchived != true)
        {
            plans = plans.Where(p => p.ArchivedAt == null);
        }

        if (!string.IsNullOrEmpty(query.PlanType))
        {
            PlanType wanted = query.PlanType switch
            {
                "inventory" => PlanType.Inventory,
                "inventory_ecommerce" => PlanType.InventoryEcommerce,
                _ => throw new ValidationFailedException("planType", "planType must be inventory or inventory_ecommerce."),
            };
            plans = plans.Where(p => p.PlanType == wanted);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(query.Q) is { } term)
        {
            plans = plans.Where(p => p.Name.ToLower().Contains(term));
        }

        var total = await plans.LongCountAsync(cancellationToken);
        var rows = await plans.OrderBy(p => p.Name.ToLower()).ThenBy(p => p.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Include(p => p.Cycles)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<PlanDto>.From([.. rows.Select(ToDto)], page, total);
    }

    public async Task<PlanDto> GetAsync(Guid planId, CancellationToken cancellationToken) =>
        ToDto(await _db.Plans.AsNoTracking().Include(p => p.Cycles).FirstOrDefaultAsync(p => p.Id == planId, cancellationToken)
            ?? throw new NotFoundException());

    public async Task<PlanDto> CreateAsync(PlanWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureEcommerceFitsType(request);
        var plan = new Plan(request.Name.Trim(), request.PlanType);
        plan.Offer(Cycles(request));
        await EnsureNameFreeAsync(plan, cancellationToken);
        _db.Plans.Add(plan);
        await SaveUniqueAsync(plan, cancellationToken);
        return await GetAsync(plan.Id, cancellationToken);
    }

    /// <summary>Running subscriptions keep their copy of the terms.</summary>
    public async Task<PlanDto> UpdateAsync(Guid planId, PlanUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await FindAsync(planId, cancellationToken);
        RowVersion.Ensure(plan, request.Version);
        EnsureEcommerceFitsType(request);
        plan.Describe(request.Name.Trim(), request.PlanType);
        plan.Offer(Cycles(request));
        await EnsureNameFreeAsync(plan, cancellationToken);
        // The plan row is written even when only its cycles changed, so its version guards them too.
        _db.Entry(plan).Property(p => p.Name).IsModified = true;
        await SaveUniqueAsync(plan, cancellationToken);
        return await GetAsync(planId, cancellationToken);
    }

    public async Task<PlanDto> ArchiveAsync(Guid planId, long version, CancellationToken cancellationToken)
    {
        var plan = await FindAsync(planId, cancellationToken);
        RowVersion.Ensure(plan, version);
        plan.Archive(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(planId, cancellationToken);
    }

    private async Task<Plan> FindAsync(Guid planId, CancellationToken cancellationToken) =>
        await _db.Plans.Include(p => p.Cycles).FirstOrDefaultAsync(p => p.Id == planId, cancellationToken)
            ?? throw new NotFoundException();

    private static void EnsureEcommerceFitsType(PlanWriteRequest request)
    {
        if (request.PlanType == PlanType.Inventory && request.Cycles.Any(c => c.Ecommerce))
        {
            throw new BusinessRuleException(SubscriptionProblemCodes.EcommerceNotInPlanType, "An Inventory Panel only plan cannot include eCommerce.");
        }
    }

    private static List<(BillingCycle Cycle, int TrialDays, PlanTerms Terms)> Cycles(PlanWriteRequest request) =>
        [.. request.Cycles.Select(c => (c.Cycle, c.TrialDays,
            new PlanTerms(c.Price, c.GraceDays, c.MaxStaff, c.MaxProducts, c.MaxOrdersPerMonth, c.ApiRequestsPerMinute, c.Ecommerce, c.Modules)))];

    private async Task SaveUniqueAsync(Plan plan, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique index is the real guard against a name taken meanwhile.
            await EnsureNameFreeAsync(plan, cancellationToken);
            throw;
        }
    }

    /// <summary>Names are unique without regard to case, archived plans included (<c>ux_plans_name</c>).</summary>
    private async Task EnsureNameFreeAsync(Plan plan, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (await _db.Plans.AnyAsync(p => p.Id != plan.Id && p.Name.ToLower() == plan.Name.ToLower(), cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(SubscriptionProblemCodes.PlanNameTaken, "Another plan already has this name.");
        }
    }

    private static PlanDto ToDto(Plan plan) => new(
        plan.Id,
        plan.Name,
        plan.PlanType,
        [.. plan.Cycles.OrderBy(c => c.Cycle).Select(c => new PlanCycleDto
        {
            Cycle = c.Cycle,
            Price = c.Price,
            TrialDays = c.TrialDays,
            GraceDays = c.GraceDays,
            MaxStaff = c.MaxStaff,
            MaxProducts = c.MaxProducts,
            MaxOrdersPerMonth = c.MaxOrdersPerMonth,
            ApiRequestsPerMinute = c.ApiRequestsPerMinute,
            Ecommerce = c.Ecommerce,
            Modules = c.Modules,
        })],
        plan.Version,
        plan.ArchivedAt is not null);
}
