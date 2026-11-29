using Kalgee.Domain.Subscriptions;

namespace Kalgee.Application.Subscriptions;

// Shapes of the plan and subscription operations in docs/api-contract.yaml.

/// <summary>One cycle of a plan, in requests and responses; a limit left out or null is unlimited.</summary>
public sealed record PlanCycleDto
{
    public required BillingCycle Cycle { get; init; }

    public required decimal Price { get; init; }

    public required int TrialDays { get; init; }

    public required int GraceDays { get; init; }

    public int? MaxStaff { get; init; }

    public int? MaxProducts { get; init; }

    public int? MaxOrdersPerMonth { get; init; }

    public int? ApiRequestsPerMinute { get; init; }

    public required bool Ecommerce { get; init; }

    public required IReadOnlyList<string> Modules { get; init; }
}

public record PlanWriteRequest
{
    public required string Name { get; init; }

    public required PlanType PlanType { get; init; }

    public required IReadOnlyList<PlanCycleDto> Cycles { get; init; }
}

public sealed record PlanUpdateRequest : PlanWriteRequest
{
    public required long Version { get; init; }
}

public sealed record PlanDto(Guid Id, string Name, PlanType PlanType, IReadOnlyList<PlanCycleDto> Cycles, long Version, bool Archived);

public sealed record PlanListQuery(int? Page, int? PageSize, string? Q, string? PlanType, bool? IncludeArchived);

public sealed record SubscriptionLimitsDto(bool Ecommerce, IReadOnlyList<string> Modules)
{
    public int? MaxStaff { get; init; }

    public int? MaxProducts { get; init; }

    public int? MaxOrdersPerMonth { get; init; }

    public int? ApiRequestsPerMinute { get; init; }
}

public sealed record SubscriptionDto(
    Guid Id,
    Guid PlanId,
    string PlanName,
    PlanType PlanType,
    BillingCycle Cycle,
    SubscriptionStatus Status,
    DateOnly StartDate,
    DateOnly EndDate,
    int GraceDays,
    decimal Price,
    SubscriptionLimitsDto Limits,
    bool CancelAtEnd,
    long Version)
{
    public DateOnly? PausedOn { get; init; }
}

public sealed record CompanySubscriptionDto(SubscriptionDto? Subscription = null);

public sealed record SubscriptionActionRequest
{
    public required SubscriptionAction Action { get; init; }

    public required string Reason { get; init; }

    public Guid? PlanId { get; init; }

    public BillingCycle? Cycle { get; init; }

    public DateOnly? StartDate { get; init; }

    public long? Version { get; init; }
}

public sealed record SubscriptionEventDto(Guid Id, string Action, SubscriptionStatus ToStatus, DateTimeOffset OccurredAt)
{
    public string? FromStatus { get; init; }

    public string? Reason { get; init; }

    public string? ActorName { get; init; }

    public string? PlanName { get; init; }

    public DateOnly? EndDate { get; init; }
}
