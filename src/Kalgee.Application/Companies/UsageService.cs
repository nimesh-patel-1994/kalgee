using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

/// <summary>The usage overview of a company (TS-006 step 4), counted live.</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: counts the users and file sizes of one named company.")]
public sealed class UsageService
{
    private readonly IAppDbContext _db;

    public UsageService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<CompanyUsageDto> GetAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (!await _db.Companies.AnyAsync(c => c.Id == companyId, cancellationToken))
        {
            throw new NotFoundException();
        }

        var users = await _db.Users.IgnoreQueryFilters().CountAsync(u => u.CompanyId == companyId, cancellationToken);
        var storage = await _db.Files.IgnoreQueryFilters().Where(f => f.CompanyId == companyId).SumAsync(f => f.SizeBytes, cancellationToken);
        // Products arrive with WB-1.4.1 and orders with PH-2; counters replace these queries in WB-1.2.2.
        return new CompanyUsageDto(users, Products: 0, OrdersThisMonth: 0, storage);
    }
}
