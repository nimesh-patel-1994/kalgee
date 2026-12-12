using System.Text.Json.Serialization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.StockMasters;

/// <summary>Where a price came from. PH-2 purchase bills write <c>purchase</c>.</summary>
public enum PriceSource
{
    [JsonStringEnumMemberName("opening")]
    Opening,

    [JsonStringEnumMemberName("stock-in")]
    StockIn,

    [JsonStringEnumMemberName("purchase")]
    Purchase,
}

/// <summary>
/// The price one lot came in at (TS-018 steps 4 and 5). Append-only (the database refuses updates and deletes) and the record itself,
/// so it is not audited.
/// </summary>
public sealed class PriceHistoryEntry : Entity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public Guid StockItemId { get; init; }

    public Guid? InventoryLotId { get; init; }

    public PriceSource Source { get; init; }

    public decimal UnitPrice { get; init; }

    public decimal Quantity { get; init; }

    public Guid? SupplierId { get; init; }

    /// <summary>Server time.</summary>
    public DateTimeOffset EffectiveAt { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public Guid? CreatedBy { get; init; }
}
