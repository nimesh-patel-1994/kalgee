namespace Kalgee.Application.Common;

/// <summary>Scoped holder of tenant and user for one request; filled by the tenant-resolution middleware.</summary>
public sealed class RequestContext : ITenantContext, ICurrentUser
{
    public Guid? CompanyId { get; set; }

    public Guid? UserId { get; set; }

    public Guid? SessionId { get; set; }
}
