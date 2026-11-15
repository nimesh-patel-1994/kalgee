namespace Kalgee.Application.Common;

/// <summary>
/// Marks a class that may call <c>IgnoreQueryFilters()</c> (auth lookup, platform services, jobs). An architecture test
/// fails on any use of <c>IgnoreQueryFilters</c> in a class without this marker (SD-105, BE-REV-006).
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class AllowCrossTenantQueryAttribute : Attribute
{
    public AllowCrossTenantQueryAttribute(string reason)
    {
        Reason = reason;
    }

    public string Reason { get; }
}
