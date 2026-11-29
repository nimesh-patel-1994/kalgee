namespace Kalgee.Domain.Subscriptions;

public enum BillingCycle
{
    Weekly,
    Monthly,
    Yearly,
}

/// <summary>Period dates (TS-008 step 3): calendar dates in the company timezone, the end date included.</summary>
public static class BillingPeriod
{
    /// <summary>
    /// Start plus 7 days, 1 month or 1 year, minus one day. A period that starts on the last day of a month runs to the day
    /// before the last day of the target month, so the next one starts at a month end again.
    /// </summary>
    public static DateOnly End(DateOnly start, BillingCycle cycle) => cycle switch
    {
        BillingCycle.Weekly => start.AddDays(6),
        BillingCycle.Monthly => NextStart(start, 1).AddDays(-1),
        BillingCycle.Yearly => NextStart(start, 12).AddDays(-1),
        _ => throw new ArgumentOutOfRangeException(nameof(cycle)),
    };

    private static DateOnly NextStart(DateOnly start, int months)
    {
        // AddMonths keeps the day or clamps it to the end of a shorter month.
        var next = start.AddMonths(months);
        return start.Day == DateTime.DaysInMonth(start.Year, start.Month)
            ? new DateOnly(next.Year, next.Month, DateTime.DaysInMonth(next.Year, next.Month))
            : next;
    }
}
