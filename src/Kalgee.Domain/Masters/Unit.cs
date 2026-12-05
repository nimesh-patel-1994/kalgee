using Kalgee.Domain.Common;

namespace Kalgee.Domain.Masters;

/// <summary>A unit of measure of one company (TS-013 step 1).</summary>
public sealed class Unit : AuditedEntity, ITenantOwned
{
    public const int MaxCodeLength = 10;

    public const int MaxNameLength = 50;

    public const int MaxDecimals = 3;

    public Guid CompanyId { get; set; }

    /// <summary>Unique in the company without regard to case.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    /// <summary>Decimals allowed in quantities of this unit.</summary>
    public int Decimals { get; set; }
}
