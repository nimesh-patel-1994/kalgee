using System.Net;

using Kalgee.Domain.Users;

namespace Kalgee.Application.Common;

/// <summary>Scoped holder of tenant and user for one request; filled by the tenant-resolution middleware.</summary>
public sealed class RequestContext : ITenantContext, ICurrentUser
{
    public Guid? CompanyId { get; set; }

    public Guid? UserId { get; set; }

    public Guid? SessionId { get; set; }

    public RoleKind? RoleKind { get; set; }

    /// <summary>The token carries <c>act</c>: a Super Admin 'login as' (TS-006).</summary>
    public bool ViaImpersonation { get; set; }

    public IPAddress? IpAddress { get; set; }

    /// <summary>Set for every HTTP request; null for background work, which the audit trail records as <c>system</c>.</summary>
    public string? TraceId { get; set; }
}
