using Kalgee.Domain.Common;

namespace Kalgee.Domain.Companies;

/// <summary>
/// One row of <c>company_status_history</c> (TS-005 step 5), never changed. The Super Admin writes it without a tenant context,
/// so it is not <see cref="ITenantOwned"/>; it has the same fail-closed query filter.
/// </summary>
public sealed class CompanyStatusChange : Entity
{
    public const int MaxReasonLength = 500;

    public required Guid CompanyId { get; init; }

    public CompanyStatus? FromStatus { get; init; }

    public required CompanyStatus ToStatus { get; init; }

    public required string Reason { get; init; }

    /// <summary>Null when the daily job made the change.</summary>
    public required Guid? ChangedBy { get; init; }

    public required DateTimeOffset ChangedAt { get; init; }

    public StatusChangeSource Source { get; init; }
}
