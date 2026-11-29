using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Companies;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Profile;

/// <summary>The contract schema <c>Me</c>, used by the sign-in answer and by <c>/v1/me</c>.</summary>
internal static class MeBuilder
{
    /// <param name="db">The data access.</param>
    /// <param name="user">The signed-in user.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <param name="actingAs">The company and end of a 'login as' session; null otherwise.</param>
    public static async Task<MeDto> BuildAsync(IAppDbContext db, User user, CancellationToken cancellationToken, (Guid CompanyId, DateTimeOffset ExpiresAt)? actingAs = null)
    {
        MeCompanyDto? company = null;
        if ((user.CompanyId ?? actingAs?.CompanyId) is { } companyId)
        {
            var row = await db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => new { c.Id, c.Name, c.Status, c.LogoFileId }).FirstOrDefaultAsync(cancellationToken);
            company = row is null ? null : new MeCompanyDto { Id = row.Id, Name = row.Name, Status = row.Status.ToDto(), LogoFileId = row.LogoFileId };
        }

        return new MeDto(user.Id, user.FullName, user.Email, user.RoleKind)
        {
            Mobile = user.Mobile,
            PhotoFileId = user.PhotoFileId,
            Company = company,
            Impersonation = actingAs is { } acting && company is not null ? new MeImpersonationDto(company.Id, company.Name, acting.ExpiresAt) : null,
            Version = user.Version,
        };
    }
}
