using Kalgee.Domain.Common;

namespace Kalgee.Domain.Masters;

/// <summary>1 from-unit = <see cref="Factor"/> to-units; the to-unit is a base unit with no conversion of its own (TS-013 step 2).</summary>
public sealed class UnitConversion : AuditedEntity, ITenantOwned
{
    public const decimal MaxFactor = 1_000_000m;

    public const int FactorDecimals = 6;

    public Guid CompanyId { get; set; }

    public required Guid FromUnitId { get; init; }

    public required Guid ToUnitId { get; init; }

    public required decimal Factor { get; init; }
}
