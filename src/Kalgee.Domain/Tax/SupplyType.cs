using System.Text.Json.Serialization;

namespace Kalgee.Domain.Tax;

/// <summary>Within one state (CGST and SGST) or between states (IGST).</summary>
public enum SupplyType
{
    [JsonStringEnumMemberName("intra-state")]
    IntraState,

    [JsonStringEnumMemberName("inter-state")]
    InterState,
}
