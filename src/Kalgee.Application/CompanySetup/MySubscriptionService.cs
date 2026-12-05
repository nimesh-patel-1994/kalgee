using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Companies;
using Kalgee.Application.Limits;
using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Subscriptions;

namespace Kalgee.Application.CompanySetup;

/// <summary>Contract schema <c>UsageMeter</c>; no maximum means unlimited.</summary>
public sealed record UsageMeterDto(int Used)
{
    public int? Max { get; init; }
}

public sealed record MySubscriptionUsageDto(UsageMeterDto Staff, UsageMeterDto Products, UsageMeterDto OrdersThisMonth, long StorageBytes);

/// <summary>Contract schema <c>MySubscription</c>.</summary>
public sealed record MySubscriptionDto(MySubscriptionUsageDto Usage)
{
    public SubscriptionDto? Subscription { get; init; }

    /// <summary>The day after the end date of a running subscription; none when it is cancelled at the end, paused or over (OQ-37).</summary>
    public DateOnly? RenewalDate { get; init; }
}

/// <summary>The subscription of the company in the tenant context with what it uses of its limits (TS-012 step 10).</summary>
public sealed class MySubscriptionService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly SubscriptionService _subscriptions;
    private readonly UsageService _usage;

    public MySubscriptionService(IAppDbContext db, ITenantContext tenant, SubscriptionService subscriptions, UsageService usage)
    {
        _db = db;
        _tenant = tenant;
        _subscriptions = subscriptions;
        _usage = usage;
    }

    public async Task<MySubscriptionDto> GetAsync(CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var current = (await _subscriptions.GetAsync(companyId, cancellationToken)).Subscription;
        var usage = await _usage.GetAsync(companyId, cancellationToken);
        // The count the staff limit uses, so that "5 of 5" is when the next one is refused.
        var staff = await PlanLimitService.StaffInUseAsync(_db, cancellationToken);
        return new MySubscriptionDto(new MySubscriptionUsageDto(
            new UsageMeterDto(staff) { Max = current?.Limits.MaxStaff },
            new UsageMeterDto(usage.Products) { Max = current?.Limits.MaxProducts },
            new UsageMeterDto(usage.OrdersThisMonth) { Max = current?.Limits.MaxOrdersPerMonth },
            usage.StorageBytes))
        {
            Subscription = current,
            RenewalDate = current is { CancelAtEnd: false, Status: SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace }
                ? current.EndDate.AddDays(1)
                : null,
        };
    }
}
