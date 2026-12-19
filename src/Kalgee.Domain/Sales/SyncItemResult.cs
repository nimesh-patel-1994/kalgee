using System.Text.Json.Serialization;

namespace Kalgee.Domain.Sales;

/// <summary>The result of one queued invoice of the offline sync (contract <c>SalesSyncResult.result</c>).</summary>
public enum SyncOutcome
{
    [JsonStringEnumMemberName("accepted")]
    Accepted,

    [JsonStringEnumMemberName("conflict")]
    Conflict,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

/// <summary>Which refusal is a conflict (the stock or the batch changed since the phone made the bill) and which a rejection (TS-032 step 8). Pure.</summary>
public static class SyncRules
{
    public const string DeviceTimeOutOfRange = "device-time-out-of-range";

    /// <summary>A conflict is shown to the user to fix; every other refusal is a rejection.</summary>
    public static SyncOutcome OutcomeOfRefusal(string code) =>
        code is "insufficient-stock" or "batch-expired" or "price-above-mrp" ? SyncOutcome.Conflict : SyncOutcome.Rejected;
}
