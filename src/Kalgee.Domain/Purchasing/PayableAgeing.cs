namespace Kalgee.Domain.Purchasing;

public enum AgeBucket
{
    NotDue,
    Days1To30,
    Days31To60,
    Days61To90,
    Over90,
}

/// <summary>One supplier's open amounts by days past due, and the credit set against them (TS-028 step 6).</summary>
public sealed record AgeingAmounts(
    decimal NotDue, decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90, decimal UnallocatedCredit)
{
    public decimal Buckets => NotDue + Days1To30 + Days31To60 + Days61To90 + Over90;

    public decimal Net => Buckets - UnallocatedCredit;

    public AgeingAmounts Plus(AgeingAmounts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(
            NotDue + other.NotDue, Days1To30 + other.Days1To30, Days31To60 + other.Days31To60, Days61To90 + other.Days61To90, Over90 + other.Over90,
            UnallocatedCredit + other.UnallocatedCredit);
    }
}

/// <summary>The buckets of the payable ageing (OQ-64): by whole days past the due date on the day asked for. Pure.</summary>
public static class PayableAgeing
{
    public static readonly AgeingAmounts Empty = new(0, 0, 0, 0, 0, 0);

    public static AgeBucket BucketOf(DateOnly dueDate, DateOnly asOf)
    {
        var late = asOf.DayNumber - dueDate.DayNumber;
        return late switch
        {
            <= 0 => AgeBucket.NotDue,
            <= 30 => AgeBucket.Days1To30,
            <= 60 => AgeBucket.Days31To60,
            <= 90 => AgeBucket.Days61To90,
            _ => AgeBucket.Over90,
        };
    }

    /// <param name="openBills">Due date and outstanding of each bill with something left to pay.</param>
    /// <param name="asOf">The day the days past due are counted on.</param>
    /// <param name="unallocatedCredit">Unallocated payments and debit-note excess of the supplier.</param>
    public static AgeingAmounts Build(IEnumerable<(DateOnly DueDate, decimal Outstanding)> openBills, DateOnly asOf, decimal unallocatedCredit)
    {
        ArgumentNullException.ThrowIfNull(openBills);
        var amounts = new decimal[5];
        foreach (var (dueDate, outstanding) in openBills)
        {
            amounts[(int)BucketOf(dueDate, asOf)] += outstanding;
        }

        return new AgeingAmounts(amounts[0], amounts[1], amounts[2], amounts[3], amounts[4], unallocatedCredit);
    }
}
