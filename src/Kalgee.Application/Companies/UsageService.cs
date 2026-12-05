using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

/// <summary>The usage overview of a company (TS-006 step 4), counted live, with the maximums of its latest subscription (TS-009 step 4).</summary>
[AllowCrossTenantQuery("Counts the users and file sizes of one named company: for the Super Admin, and for a company about itself.")]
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
        var plan = await _db.Subscriptions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.CompanyId == companyId)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        // Products arrive with WB-1.4.1 and orders with PH-2.
        return new CompanyUsageDto(users, Products: 0, OrdersThisMonth: 0, storage)
        {
            MaxStaff = plan?.MaxStaff,
            MaxProducts = plan?.MaxProducts,
            MaxOrdersPerMonth = plan?.MaxOrdersPerMonth,
        };
    }
}
