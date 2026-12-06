using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Tax;

/// <summary>What a rate change is about: the company's default or one product.</summary>
public enum TaxRateChangeScope
{
    [JsonStringEnumMemberName("default")]
    Default,

    [JsonStringEnumMemberName("product")]
    Product,
}

/// <summary>How the rates were changed.</summary>
public enum TaxRateChangeSource
{
    [JsonStringEnumMemberName("manual")]
    Manual,

    [JsonStringEnumMemberName("apply-default")]
    ApplyDefault,

    [JsonStringEnumMemberName("import")]
    Import,
}

/// <summary>
/// One row of <c>tax_rate_changes</c> (TS-014 step 5): who changed which rates, and when. Only ever added to; it is the record
/// itself, so it is not audited again.
/// </summary>
public sealed class TaxRateChange : Entity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public required TaxRateChangeScope Scope { get; init; }

    public Guid? ProductId { get; init; }

    public required TaxRateChangeSource Source { get; init; }

    /// <summary>The old rates are null on the first save of the default.</summary>
    public decimal? OldCgst { get; init; }

    public decimal? OldSgst { get; init; }

    public decimal? OldIgst { get; init; }

    public required decimal NewCgst { get; init; }

    public required decimal NewSgst { get; init; }

    public required decimal NewIgst { get; init; }

    public int ProductsAffected { get; init; }

    public Guid? ChangedBy { get; init; }

    public bool ViaImpersonation { get; init; }

    public required DateTimeOffset ChangedAt { get; init; }
}
