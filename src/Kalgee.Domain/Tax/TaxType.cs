using System.Text.Json.Serialization;

namespace Kalgee.Domain.Tax;

/// <summary>How a supply is taxed; only <see cref="Taxable"/> carries tax.</summary>
public enum TaxType
{
    [JsonStringEnumMemberName("taxable")]
    Taxable,

    [JsonStringEnumMemberName("nil-rated")]
    NilRated,

    [JsonStringEnumMemberName("exempt")]
    Exempt,

    [JsonStringEnumMemberName("zero-rated")]
    ZeroRated,
}
