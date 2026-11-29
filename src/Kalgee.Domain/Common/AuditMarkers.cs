namespace Kalgee.Domain.Common;

/// <summary>The audit trail writes the value of this property as <c>***</c> (TS-004 step 2).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AuditMaskedAttribute : Attribute;

/// <summary>The audit trail skips this property, or the whole entity type (TS-004 step 2).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class)]
public sealed class NotAuditedAttribute : Attribute;

/// <summary>The <c>entityType</c> the audit trail records, when it differs from the camel-cased class name.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AuditNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
