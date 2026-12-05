using Kalgee.Domain.Common;

namespace Kalgee.Domain.Platform;

/// <summary>A category every company can use, on two levels (TS-011 step 6).</summary>
public sealed class GlobalCategory : AuditedEntity
{
    public const int MaxNameLength = 80;

    public required string Name { get; set; }

    /// <summary>Null for a top-level category; the parent is always top-level.</summary>
    public Guid? ParentId { get; set; }

    public required ComplianceProfileCode ProfileCode { get; set; }
}
