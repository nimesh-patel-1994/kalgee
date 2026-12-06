using Kalgee.Domain.Common;

namespace Kalgee.Domain.Masters;

/// <summary>A brand of one company (TS-013 step 10).</summary>
public sealed class Brand : AuditedEntity, ITenantOwned
{
    public const int MaxNameLength = 80;

    public Guid CompanyId { get; set; }

    /// <summary>Unique in the company without regard to case.</summary>
    public required string Name { get; set; }
}
