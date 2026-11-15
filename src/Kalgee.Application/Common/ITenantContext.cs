namespace Kalgee.Application.Common;

/// <summary>The company of the current request, resolved from the access token (TS-001 step 3). Null for anonymous requests.</summary>
public interface ITenantContext
{
    Guid? CompanyId { get; }
}
