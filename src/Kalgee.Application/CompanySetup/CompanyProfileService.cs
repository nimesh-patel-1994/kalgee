using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Companies;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Domain.Files;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.CompanySetup;

/// <summary>The company's own profile, as its Admin edits it (TS-012 step 1). The company comes from the request only.</summary>
public sealed class CompanyProfileService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public CompanyProfileService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<CompanyProfileDto> GetAsync(CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId && c.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException();
        var stateName = await _db.GstStates.Where(s => s.Code == company.StateCode).Select(s => s.Name).FirstAsync(cancellationToken);
        return new CompanyProfileDto(
            company.Id,
            company.Name,
            company.Gstin,
            company.Pan,
            company.StateCode,
            stateName,
            new AddressDto(company.AddressLine1, company.City, company.Pincode, company.AddressLine2),
            company.ContactEmail,
            company.ContactPhone,
            company.Currency,
            company.Timezone,
            company.FyStartMonth,
            company.Version)
        {
            LogoFileId = company.LogoFileId,
        };
    }

    /// <summary>GSTIN, PAN, currency, timezone and financial year stay with the Super Admin (REQ-006, OQ-25).</summary>
    public async Task<CompanyProfileDto> UpdateAsync(CompanyProfileUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = CompanyId();
        var company = await _db.Companies.FirstOrDefaultAsync(c => c.Id == companyId && c.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException();
        await _db.EnsureNotOffboardingAsync(companyId, cancellationToken);
        RowVersion.Ensure(company, request.Version);

        var current = company.Profile;
        var next = current with
        {
            Name = request.Name?.Trim() ?? current.Name,
            AddressLine1 = request.Address?.Line1.Trim() ?? current.AddressLine1,
            AddressLine2 = request.Address is null ? current.AddressLine2 : request.Address.Line2.TrimToNull(),
            City = request.Address?.City.Trim() ?? current.City,
            Pincode = request.Address?.Pincode ?? current.Pincode,
            ContactEmail = request.ContactEmail is null
                ? current.ContactEmail
                : EmailAddress.Normalize(request.ContactEmail) ?? throw new ValidationFailedException("contactEmail", "Enter a valid email address."),
            ContactPhone = request.ContactPhone?.Trim() ?? current.ContactPhone,
            LogoFileId = request.Has(nameof(request.LogoFileId)) ? request.LogoFileId : current.LogoFileId,
        };
        // A new logo is a file of the company; the current one may be a platform file set by the Super Admin (TS-012 step 2).
        if (next.LogoFileId != current.LogoFileId && next.LogoFileId is { } logoId
            && !await _db.Files.AnyAsync(f => f.Id == logoId && f.Purpose == StoredFile.PurposeCompanyLogo, cancellationToken))
        {
            throw new ValidationFailedException("logoFileId", "Upload the logo first.");
        }

        company.Apply(next);
        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(cancellationToken);
    }

    private Guid CompanyId() => _tenant.CompanyId ?? throw new ForbiddenException();
}
