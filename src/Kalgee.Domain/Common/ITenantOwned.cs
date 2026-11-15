namespace Kalgee.Domain.Common;

/// <summary>
/// Marks a tenant table (<c>company_id uuid not null</c>). The global query filter and the write guard are applied
/// by convention to every implementing type (SD-105); never set <see cref="CompanyId"/> by hand.
/// </summary>
public interface ITenantOwned
{
    Guid CompanyId { get; set; }
}
