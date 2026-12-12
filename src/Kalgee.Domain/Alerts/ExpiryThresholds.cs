namespace Kalgee.Domain.Alerts;

/// <summary>Which expiry alert a holding is due (TS-019 step 2, OQ-48).</summary>
public static class ExpiryThresholds
{
    /// <summary>
    /// The smallest threshold not below the days left, 0 once expired, null while it is further away than every threshold: a late run
    /// raises only the alert that fits now.
    /// </summary>
    public static int? Pick(int daysLeft, IEnumerable<int> thresholds) =>
        daysLeft < 0 ? 0 : thresholds.Where(t => t >= daysLeft).Select(t => (int?)t).Min();
}
