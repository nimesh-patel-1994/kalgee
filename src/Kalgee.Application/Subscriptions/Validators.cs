using FluentValidation;

using Kalgee.Domain.Access;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;

namespace Kalgee.Application.Subscriptions;

public sealed class PlanCycleValidator : AbstractValidator<PlanCycleDto>
{
    /// <summary>The largest value of <c>numeric(18,2)</c>.</summary>
    private const decimal MaxPrice = 9_999_999_999_999_999.99m;

    /// <summary>Modules that are always on (TS-009 step 2) and have no permission module of their own.</summary>
    private static readonly string[] ModulesWithoutPermissions = ["dashboard", "settings"];

    private static readonly HashSet<string> KnownModules = [.. ModuleCatalogue.All.Select(m => m.Code), .. ModulesWithoutPermissions];

    public PlanCycleValidator()
    {
        RuleFor(c => c.Cycle).IsInEnum();
        RuleFor(c => c.Price).InclusiveBetween(0, MaxPrice)
            .Must(price => decimal.Round(price, 2) == price).WithMessage("Use at most two decimal places.");
        RuleFor(c => c.TrialDays).InclusiveBetween(0, 366);
        RuleFor(c => c.GraceDays).InclusiveBetween(0, 90);
        RuleFor(c => c.MaxStaff).GreaterThanOrEqualTo(0);
        RuleFor(c => c.MaxProducts).GreaterThanOrEqualTo(0);
        RuleFor(c => c.MaxOrdersPerMonth).GreaterThanOrEqualTo(0);
        RuleFor(c => c.ApiRequestsPerMinute).InclusiveBetween(60, 100_000);
        RuleFor(c => c.Modules).Cascade(CascadeMode.Stop).NotNull()
            .Must(modules => modules.All(m => m is not null && KnownModules.Contains(m))).WithMessage("Choose module codes from the module list.")
            .Must(modules => modules.Distinct(StringComparer.Ordinal).Count() == modules.Count).WithMessage("List every module once.");
    }
}

public sealed class PlanWriteRequestValidator : AbstractValidator<PlanWriteRequest>
{
    public PlanWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Plan.MaxNameLength);
        RuleFor(r => r.PlanType).IsInEnum();
        RuleFor(r => r.Cycles).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(cycles => cycles.All(c => c is not null) && cycles.Select(c => c.Cycle).Distinct().Count() == cycles.Count)
            .WithMessage("Define each of the weekly, monthly and yearly cycles at most once.");
        RuleForEach(r => r.Cycles).SetValidator(new PlanCycleValidator());
    }
}

public sealed class PlanUpdateRequestValidator : AbstractValidator<PlanUpdateRequest>
{
    public PlanUpdateRequestValidator()
    {
        Include(new PlanWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class SubscriptionActionRequestValidator : AbstractValidator<SubscriptionActionRequest>
{
    public SubscriptionActionRequestValidator()
    {
        RuleFor(r => r.Action).IsInEnum();
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(CompanyStatusChange.MaxReasonLength);
        RuleFor(r => r.PlanId).NotNull().WithMessage("Choose a plan.")
            .When(r => r.Action is SubscriptionAction.Assign or SubscriptionAction.Upgrade or SubscriptionAction.Downgrade);
        RuleFor(r => r.Cycle).NotNull().WithMessage("Choose a billing cycle.").When(r => r.Action == SubscriptionAction.Assign);
        RuleFor(r => r.Cycle).IsInEnum();
        RuleFor(r => r.StartDate).InclusiveBetween(new DateOnly(2000, 1, 1), new DateOnly(2100, 12, 31));
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}
