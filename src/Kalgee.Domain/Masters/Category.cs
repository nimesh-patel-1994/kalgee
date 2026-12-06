using Kalgee.Domain.Common;
using Kalgee.Domain.Platform;

namespace Kalgee.Domain.Masters;

/// <summary>
/// An own category of one company, on two levels (TS-013 steps 4 to 7): at most one of <see cref="ParentId"/> (an own top-level
/// category) and <see cref="GlobalParentId"/> (a global top-level one) is set.
/// </summary>
public sealed class Category : AuditedEntity, ITenantOwned
{
    public const int MaxNameLength = 80;

    public Guid CompanyId { get; set; }

    /// <summary>Unique under its parent without regard to case.</summary>
    public required string Name { get; set; }

    public Guid? ParentId { get; set; }

    public Guid? GlobalParentId { get; set; }

    public required ComplianceProfileCode ProfileCode { get; set; }
}
