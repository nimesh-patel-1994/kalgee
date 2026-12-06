using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Limits;

/// <summary>The plan limits of the company in the tenant context (TS-009 step 1). Products and orders follow with their modules.</summary>
public interface ILimitService
{
    /// <summary>
    /// Refuses when the plan allows no further staff member. Call inside the transaction that creates or activates one: the company
    /// stays locked until it ends, so parallel requests cannot pass the limit (SEC-BE-016).
    /// </summary>
    Task EnsureCanCreateStaffAsync(CancellationToken cancellationToken);

    /// <summary>Refuses when the plan allows no further active product (TS-016 step 8); the same locking rule as for staff.</summary>
    Task EnsureCanCreateProductAsync(CancellationToken cancellationToken);

    /// <summary>The request rate of the plan, or null when it sets none.</summary>
    Task<int?> GetApiRequestsPerMinuteAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Reads the limits copied onto the latest subscription. A company that never had one, or a limit left empty, is unlimited.
/// Lowering a limit removes nothing; only new staff are refused.
/// </summary>
public sealed class PlanLimitService : ILimitService
{
    public const string PlanLimitReached = "plan-limit-reached";

    private const string StaffUpgradeHint = "Upgrade the plan to add more staff, or deactivate a staff member.";
    private const string ProductUpgradeHint = "Upgrade the plan to add more products, or deactivate a product.";

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public PlanLimitService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public Task<int?> GetApiRequestsPerMinuteAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        return LatestOf(_db, companyId).Select(s => s.ApiRequestsPerMinute).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>The subscriptions of the company in the tenant context, the latest first.</summary>
    internal static IQueryable<Subscription> LatestOf(IAppDbContext db, Guid companyId) => db.Subscriptions.AsNoTracking()
        .Where(s => s.CompanyId == companyId)
        .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id);

    /// <summary>The staff that count against the limit: the invited and active ones of the company in the tenant context.</summary>
    internal static Task<int> StaffInUseAsync(IAppDbContext db, CancellationToken cancellationToken) => db.Users.CountAsync(
        u => u.RoleKind == RoleKind.Staff && (u.Status == UserStatus.Invited || u.Status == UserStatus.Active), cancellationToken);

    public async Task EnsureCanCreateStaffAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        await _db.LockCompanyLimitsAsync(companyId, cancellationToken);
        var max = await LatestOf(_db, companyId)
            .Select(s => s.MaxStaff)
            .FirstOrDefaultAsync(cancellationToken);
        if (max is not { } limit)
        {
            return;
        }

        var used = await StaffInUseAsync(_db, cancellationToken);
        if (used >= limit)
        {
            throw new BusinessRuleException(PlanLimitReached, $"The plan allows {limit} staff users and {used} are in use. {StaffUpgradeHint}")
            {
                Extensions = new Dictionary<string, object>
                {
                    ["limit"] = "staff",
                    ["used"] = used,
                    ["max"] = limit,
                    ["upgradeHint"] = StaffUpgradeHint,
                },
            };
        }
    }

    public async Task EnsureCanCreateProductAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        await _db.LockCompanyLimitsAsync(companyId, cancellationToken);
        var max = await LatestOf(_db, companyId)
            .Select(s => s.MaxProducts)
            .FirstOrDefaultAsync(cancellationToken);
        if (max is not { } limit)
        {
            return;
        }

        var used = await _db.Products.CountAsync(p => p.Active, cancellationToken);
        if (used >= limit)
        {
            throw new BusinessRuleException(PlanLimitReached, $"The plan allows {limit} products and {used} are in use. {ProductUpgradeHint}")
            {
                Extensions = new Dictionary<string, object>
                {
                    ["limit"] = "products",
                    ["used"] = used,
                    ["max"] = limit,
                    ["upgradeHint"] = ProductUpgradeHint,
                },
            };
        }
    }
}
