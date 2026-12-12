using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.StockMasters;

/// <summary>The contract's <c>PackingKind</c>; the database holds the same spelling.</summary>
public enum PackingKind
{
    [JsonStringEnumMemberName("box")]
    Box,

    [JsonStringEnumMemberName("pouch")]
    Pouch,

    [JsonStringEnumMemberName("bottle")]
    Bottle,

    [JsonStringEnumMemberName("cap")]
    Cap,

    [JsonStringEnumMemberName("carton")]
    Carton,

    [JsonStringEnumMemberName("other")]
    Other,
}

/// <summary>A packing item of one company (TS-018 step 2); the name is unique per company without regard to case.</summary>
public sealed class PackingItem : AuditedEntity, ITenantOwned, IAudited
{
    public const int MaxNameLength = 200;

    public Guid CompanyId { get; set; }

    public required string Name { get; set; }

    public PackingKind Kind { get; set; }

    public Guid UnitId { get; set; }

    public decimal? Price { get; set; }

    public bool Active { get; set; } = true;
}
