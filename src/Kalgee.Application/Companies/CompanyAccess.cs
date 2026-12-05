using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

public static class CompanyProblemCodes
{
    public const string GstinTaken = "gstin-taken";
    public const string PanTaken = "pan-taken";
    public const string CompanyAdminExists = "company-admin-exists";
    public const string InvalidStatusTransition = "invalid-status-transition";
}

internal static class CompanyAccess
{
    /// <summary>The users of a suspended or soft-deleted company cannot sign in or use a session (TS-002 step 3).</summary>
    public static Task<bool> IsCompanyBlockedAsync(this IAppDbContext db, Guid companyId, CancellationToken cancellationToken) =>
        db.Companies.AnyAsync(c => c.Id == companyId && (c.Status == CompanyStatus.Suspended || c.DeletedAt != null), cancellationToken);

    /// <summary>A company with an open offboarding request gets no new invoices or changes; payments of open invoices are still recorded.</summary>
    public static async Task EnsureNotOffboardingAsync(this IAppDbContext db, Guid companyId, CancellationToken cancellationToken)
    {
        if (await db.OffboardingRequests.AnyAsync(
                o => o.CompanyId == companyId && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled,
                cancellationToken))
        {
            throw new BusinessRuleException(OffboardingProblemCodes.Open, "The company is being offboarded. Cancel the offboarding first.");
        }
    }
}
