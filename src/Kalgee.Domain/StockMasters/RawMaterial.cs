using System.Text.RegularExpressions;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.StockMasters;

/// <summary>A raw material of one company (TS-018 step 1). Its stock is held in lots by its <c>stock_items</c> row.</summary>
public sealed partial class RawMaterial : AuditedEntity, ITenantOwned, IAudited
{
    public const int MaxCodeLength = 30;

    public const int MaxNameLength = 200;

    public Guid CompanyId { get; set; }

    /// <summary>Unique per company without regard to case (409 <c>code-taken</c>).</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public Guid UnitId { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? DefaultSupplierId { get; set; }

    /// <summary>Pre-fills stock-in.</summary>
    public decimal? StandardPrice { get; set; }

    public bool Active { get; set; } = true;

    public static bool IsValidCode(string? code) => code is not null && CodePattern().IsMatch(code);

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,30}\z")]
    private static partial Regex CodePattern();
}
