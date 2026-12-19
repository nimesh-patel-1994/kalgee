namespace Kalgee.Domain.Sales;

/// <summary>
/// Which device times the sync accepts (REQ-146, OQ-87): not more than 5 minutes ahead of the server and at most 7 days old. The
/// device time is data only; the invoice number and the server time always come from the server. Pure.
/// </summary>
public static class DeviceTimeRule
{
    public static readonly TimeSpan MaxAhead = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public static bool IsAcceptable(DateTimeOffset deviceTime, DateTimeOffset serverNow) =>
        deviceTime <= serverNow + MaxAhead && deviceTime >= serverNow - MaxAge;
}
