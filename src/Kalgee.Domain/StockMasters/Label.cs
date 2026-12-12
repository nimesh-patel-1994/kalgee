using Kalgee.Domain.Common;

namespace Kalgee.Domain.StockMasters;

/// <summary>A label of a product in one size and language (TS-018 step 3); that combination is unique per company.</summary>
public sealed class Label : AuditedEntity, ITenantOwned, IAudited
{
    public const int MaxNameLength = 200;

    public const int MaxSizeLength = 40;

    public const int MaxLanguageLength = 30;

    public Guid CompanyId { get; set; }

    public required string Name { get; set; }

    public Guid ProductId { get; set; }

    public required string Size { get; set; }

    public required string Language { get; set; }

    public Guid UnitId { get; set; }

    public decimal? Price { get; set; }

    /// <summary>An own file of purpose <c>label-design</c>; a reference only, never read by the server.</summary>
    public Guid? DesignFileId { get; set; }

    public bool Active { get; set; } = true;
}
