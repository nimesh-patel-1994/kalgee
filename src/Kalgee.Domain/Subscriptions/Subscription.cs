using Kalgee.Domain.Common;

namespace Kalgee.Domain.Subscriptions;

public enum SubscriptionStatus
{
    Trial,
    Active,
    Grace,
    Expired,
    Paused,
    Cancelled,
}

public enum SubscriptionAction
{
    Assign,
    Upgrade,
    Downgrade,
    Renew,
    Pause,
    Resume,
    Cancel,
}

/// <summary>
/// The subscription of a company and its life cycle (TS-008). Price, grace days and limits are a copy taken from the plan cycle,
/// so editing a plan changes no running subscription. All dates are calendar dates in the company timezone. Not
/// <see cref="ITenantOwned"/>: the Super Admin and the jobs write it without a tenant context; it has the same fail-closed
/// query filter.
/// </summary>
public sealed class Subscription : AuditedEntity
{
    // For EF Core.
    private Subscription()
    {
    }

    public Guid CompanyId { get; private set; }

    public Guid PlanId { get; private set; }

    public BillingCycle Cycle { get; private set; }

    public SubscriptionStatus Status { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>The last day of the period or of the trial.</summary>
    public DateOnly EndDate { get; private set; }

    public decimal Price { get; private set; }

    public int GraceDays { get; private set; }

    public int? MaxStaff { get; private set; }

    public int? MaxProducts { get; private set; }

    public int? MaxOrdersPerMonth { get; private set; }

    public int? ApiRequestsPerMinute { get; private set; }

    public bool Ecommerce { get; private set; }

#pragma warning disable CA1819 // mapped to text[]
    public string[] Modules { get; private set; } = [];
#pragma warning restore CA1819

    public DateOnly? PausedOn { get; private set; }

    /// <summary>Cancelled: it ends at the end date without a grace period.</summary>
    public bool CancelAtEnd { get; private set; }

    /// <summary>A company has at most one current subscription (index <c>ux_subscriptions_company_current</c>).</summary>
    public bool IsCurrent => Status is SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace or SubscriptionStatus.Paused;

    /// <summary>A new subscription from <paramref name="start"/>; a trial when the plan cycle has trial days.</summary>
    public static Subscription Assign(Guid companyId, Guid planId, BillingCycle cycle, int trialDays, PlanTerms terms, DateOnly start)
    {
        var subscription = new Subscription
        {
            CompanyId = companyId,
            Status = trialDays > 0 ? SubscriptionStatus.Trial : SubscriptionStatus.Active,
            StartDate = start,
            EndDate = trialDays > 0 ? start.AddDays(trialDays - 1) : BillingPeriod.End(start, cycle),
        };
        subscription.Take(planId, cycle, terms);
        return subscription;
    }

    /// <summary>Whether the action may be applied now. <c>Assign</c> means "a new subscription may follow this one".</summary>
    public bool Allows(SubscriptionAction action) => action switch
    {
        SubscriptionAction.Assign => !IsCurrent,
        SubscriptionAction.Upgrade or SubscriptionAction.Downgrade => IsCurrent,
        SubscriptionAction.Renew => Status != SubscriptionStatus.Paused,
        SubscriptionAction.Pause => Status == SubscriptionStatus.Active,
        SubscriptionAction.Resume => Status == SubscriptionStatus.Paused,
        SubscriptionAction.Cancel => !CancelAtEnd && Status is SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace,
        _ => false,
    };

    /// <summary>
    /// <see cref="Allows(SubscriptionAction)"/> as of <paramref name="today"/>, because the status may be behind until the daily
    /// job runs: no pause after the end date, and no change or cancellation of a subscription that has run out.
    /// </summary>
    public bool Allows(SubscriptionAction action, DateOnly today) => Allows(action) && action switch
    {
        SubscriptionAction.Pause => today <= EndDate,
        SubscriptionAction.Upgrade or SubscriptionAction.Downgrade or SubscriptionAction.Cancel => !HasRunOut(today),
        _ => true,
    };

    /// <summary>Upgrade or downgrade: the new terms apply at once; the dates and the status stay.</summary>
    public void ChangePlan(SubscriptionAction action, Guid planId, BillingCycle cycle, PlanTerms terms)
    {
        if (action is not (SubscriptionAction.Upgrade or SubscriptionAction.Downgrade))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        Require(action);
        Take(planId, cycle, terms);
    }

    /// <summary>
    /// One more cycle from the current end date; it also undoes a cancellation. <paramref name="terms"/> are the plan cycle's
    /// terms of today, or null to keep the copy when the plan no longer offers the cycle.
    /// </summary>
    public void Renew(PlanTerms? terms, DateOnly today)
    {
        Require(SubscriptionAction.Renew);
        if (terms is not null)
        {
            Take(PlanId, Cycle, terms);
        }

        EndDate = BillingPeriod.End(EndDate.AddDays(1), Cycle);
        CancelAtEnd = false;
        // A period that is already over leaves it in grace or expired.
        Status = SubscriptionStatus.Active;
        Advance(today);
    }

    /// <summary>
    /// A paid invoice (TS-010 step 6): the subscription runs to the end of the invoiced period when that is later, so an earlier
    /// renewal is not counted twice. It renews an ended or cancelled one; a paused one stays paused.
    /// </summary>
    /// <returns>True when the end date moved.</returns>
    public bool PaidThrough(DateOnly periodEnd, DateOnly today)
    {
        if (periodEnd <= EndDate)
        {
            return false;
        }

        EndDate = periodEnd;
        CancelAtEnd = false;
        if (Status != SubscriptionStatus.Paused)
        {
            // A period that is already over leaves it in grace or expired.
            Status = SubscriptionStatus.Active;
            Advance(today);
        }

        return true;
    }

    public void Pause(DateOnly today)
    {
        if (!Allows(SubscriptionAction.Pause, today))
        {
            throw new InvalidOperationException($"A {Status} subscription ending {EndDate:O} cannot be paused on {today:O}.");
        }

        Status = SubscriptionStatus.Paused;
        PausedOn = today;
    }

    /// <summary>The end date moves by the paused days.</summary>
    public void Resume(DateOnly today)
    {
        Require(SubscriptionAction.Resume);
        EndDate = EndDate.AddDays(Math.Max(0, today.DayNumber - (PausedOn ?? today).DayNumber));
        PausedOn = null;
        Status = SubscriptionStatus.Active;
        Advance(today);
    }

    public void Cancel(DateOnly today)
    {
        Require(SubscriptionAction.Cancel);
        CancelAtEnd = true;
        Advance(today);
    }

    /// <summary>
    /// What the passing of time does (TS-008 step 7): after the end date grace, after the grace days expired; a cancelled one ends
    /// at the end date. A paused or finished subscription does not move.
    /// </summary>
    /// <returns>True when the status changed.</returns>
    public bool Advance(DateOnly today)
    {
        if (Status is not (SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace) || today <= EndDate)
        {
            return false;
        }

        var next = CancelAtEnd ? SubscriptionStatus.Cancelled
            : today.DayNumber > EndDate.DayNumber + GraceDays ? SubscriptionStatus.Expired
            : SubscriptionStatus.Grace;
        if (next == Status)
        {
            return false;
        }

        Status = next;
        return true;
    }

    /// <summary>Time alone ends it: past the grace days, or past the end date when cancelled.</summary>
    private bool HasRunOut(DateOnly today) =>
        Status is SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.Grace
        && today > EndDate
        && (CancelAtEnd || today.DayNumber > EndDate.DayNumber + GraceDays);

    private void Require(SubscriptionAction action)
    {
        if (!Allows(action))
        {
            throw new InvalidOperationException($"{action} is not allowed for a {Status} subscription.");
        }
    }

    private void Take(Guid planId, BillingCycle cycle, PlanTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        PlanId = planId;
        Cycle = cycle;
        Price = terms.Price;
        GraceDays = terms.GraceDays;
        MaxStaff = terms.MaxStaff;
        MaxProducts = terms.MaxProducts;
        MaxOrdersPerMonth = terms.MaxOrdersPerMonth;
        ApiRequestsPerMinute = terms.ApiRequestsPerMinute;
        Ecommerce = terms.Ecommerce;
        Modules = [.. terms.Modules];
    }
}
