namespace Kalgee.Api.Authorization;

/// <summary>
/// Leaves a route with a parameter out of the cross-tenant regression suite (TS-007), with the reason why it cannot reach the data
/// of a company. Every other such route must be covered by the suite.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class CrossTenantExemptAttribute : Attribute
{
    public CrossTenantExemptAttribute(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Reason = reason;
    }

    public string Reason { get; }
}
