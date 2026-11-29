using Kalgee.Domain.Common;

namespace Kalgee.Domain.Usage;

/// <summary>
/// A metered total of a company in one month (<c>yyyy-MM</c>, UTC), written by the usage flush with an upsert (TS-009 step 4). Not
/// <see cref="ITenantOwned"/>: the flush writes it without a tenant context; it has the same fail-closed query filter.
/// </summary>
public sealed class UsageCounter : AuditedEntity
{
    public const string ApiRequests = "api_requests";

    public Guid CompanyId { get; set; }

    public string Metric { get; set; } = string.Empty;

    public string Period { get; set; } = string.Empty;

    public long Value { get; set; }
}
