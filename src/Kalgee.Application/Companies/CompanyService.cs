using System.Linq.Expressions;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Companies;

public sealed record CompanyListQuery(int? Page, int? PageSize, string? Q, string? Status, bool? IncludeDeleted, string? Sort);

/// <summary>Companies as the Super Admin manages them (TS-005 steps 1 to 4 and 6).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin: reads the Admin, users and logo file of any company.")]
public sealed class CompanyService
{
    private static readonly Dictionary<string, Expression<Func<Company, object?>>> SortFields = new()
    {
        ["name"] = c => c.Name,
        ["createdAt"] = c => c.CreatedAt,
        ["status"] = c => c.Status,
    };

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly SessionRevoker _revoker;

    public CompanyService(IAppDbContext db, IClock clock, ICurrentUser currentUser, SessionRevoker revoker)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _revoker = revoker;
    }

    public async Task<PageResult<CompanySummaryDto>> ListAsync(CompanyListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        if (string.Equals(query.Sort?.Trim(), "-status", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationFailedException("sort", "sort must be one of: name, -name, createdAt, -createdAt, status.");
        }

        var sort = SortSpec<Company>.Parse(query.Sort, SortFields, "name");
        var companies = _db.Companies.AsNoTracking();
        if (query.IncludeDeleted != true)
        {
            companies = companies.Where(c => c.DeletedAt == null);
        }

        if (!string.IsNullOrEmpty(query.Status))
        {
            CompanyStatus wanted = query.Status switch
            {
                "trial" => CompanyStatus.Trial,
                "active" => CompanyStatus.Active,
                "expired" => CompanyStatus.Expired,
                "suspended" => CompanyStatus.Suspended,
                _ => throw new ValidationFailedException("status", "status must be trial, active, expired or suspended."),
            };
            companies = companies.Where(c => c.Status == wanted);
        }

        if (SearchTerm.Parse(query.Q) is { } term)
        {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
            companies = companies.Where(c => c.Name.ToLower().Contains(term) || c.Gstin.ToLower().Contains(term));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await companies.LongCountAsync(cancellationToken);
        var rows = await sort.Apply(companies).ThenBy(c => c.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Gstin,
                c.Status,
                c.StateCode,
                c.CreatedAt,
                c.DeletedAt,
                AdminName = _db.Users.IgnoreQueryFilters()
                    .Where(u => u.CompanyId == c.Id && u.RoleKind == RoleKind.CompanyAdmin)
                    .Select(u => u.FullName)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var items = rows
            .Select(c => new CompanySummaryDto(c.Id, c.Name, c.Gstin, c.Status.ToDto(), c.StateCode)
            {
                AdminName = c.AdminName,
                CreatedAt = c.CreatedAt,
                Deleted = c.DeletedAt is not null,
            })
            .ToList();
        return PageResult<CompanySummaryDto>.From(items, page, total);
    }

    /// <summary>A soft-deleted company can still be read (the list shows it on request).</summary>
    public async Task<CompanyDto> GetAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var company = await _db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, cancellationToken)
            ?? throw new NotFoundException();
        var adminName = await _db.Users.IgnoreQueryFilters()
            .Where(u => u.CompanyId == companyId && u.RoleKind == RoleKind.CompanyAdmin)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);
        var stateName = await _db.GstStates.Where(s => s.Code == company.StateCode).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken);
        var address = new AddressDto(company.AddressLine1, company.City, company.Pincode, company.AddressLine2);
        return new CompanyDto(
            company.Id,
            company.Name,
            company.Gstin,
            company.Status.ToDto(),
            company.StateCode,
            company.Pan,
            address,
            company.ContactEmail,
            company.ContactPhone,
            company.Currency,
            company.Timezone,
            company.FyStartMonth,
            company.Version)
        {
            AdminName = adminName,
            HasAdmin = adminName is not null,
            CreatedAt = company.CreatedAt,
            UpdatedAt = company.UpdatedAt,
            Deleted = company.DeletedAt is not null,
            StateName = stateName,
            LogoFileId = company.LogoFileId,
        };
    }

    public async Task<CompanyDto> CreateAsync(CompanyCreateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var changedBy = _currentUser.UserId ?? throw new ForbiddenException();
        var gstin = ParseGstin(request.Gstin);
        var profile = new CompanyProfile(
            request.Name.Trim(),
            request.Address.Line1.Trim(),
            Optional(request.Address.Line2),
            request.Address.City.Trim(),
            request.Address.Pincode,
            NormaliseEmail(request.ContactEmail),
            request.ContactPhone.Trim(),
            NormaliseCurrency(request.Currency ?? CompanyProfile.DefaultCurrency),
            request.Timezone ?? CompanyProfile.DefaultTimezone,
            request.FyStartMonth ?? CompanyProfile.DefaultFyStartMonth,
            request.LogoFileId);
        await EnsureLogoAsync(profile.LogoFileId, cancellationToken);
        var status = request.InitialStatus == InitialCompanyStatus.Active ? CompanyStatus.Active : CompanyStatus.Trial;
        var company = new Company(profile, gstin, status);
        await ThrowIfTakenAsync(company, cancellationToken);

        _db.Companies.Add(company);
        _db.CompanyStatusHistory.Add(new CompanyStatusChange
        {
            CompanyId = company.Id,
            ToStatus = status,
            Reason = "Company created",
            ChangedBy = changedBy,
            ChangedAt = _clock.UtcNow,
        });
        await SaveUniqueAsync(company, cancellationToken);
        return await GetAsync(company.Id, cancellationToken);
    }

    /// <summary>Profile edits and the GSTIN or PAN correction, which only the Super Admin can make (REQ-006).</summary>
    public async Task<CompanyDto> UpdateAsync(Guid companyId, CompanyUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var company = await FindOpenToChangeAsync(companyId, cancellationToken);
        RowVersion.Ensure(company, request.Version);

        if (request.Gstin is not null || request.Pan is not null)
        {
            var gstin = ParseGstin(request.Gstin ?? company.Gstin);
            var pan = Pan.Parse(request.Pan ?? company.Pan);
            if (pan is null || !pan.Matches(gstin))
            {
                throw new ValidationFailedException(request.Pan is null ? "gstin" : "pan", CompanyRules.PanMismatch);
            }

            company.Register(gstin);
        }

        var current = company.Profile;
        var next = current with
        {
            Name = request.Name?.Trim() ?? current.Name,
            AddressLine1 = request.Address?.Line1.Trim() ?? current.AddressLine1,
            AddressLine2 = request.Address is null ? current.AddressLine2 : Optional(request.Address.Line2),
            City = request.Address?.City.Trim() ?? current.City,
            Pincode = request.Address?.Pincode ?? current.Pincode,
            ContactEmail = request.ContactEmail is null ? current.ContactEmail : NormaliseEmail(request.ContactEmail),
            ContactPhone = request.ContactPhone?.Trim() ?? current.ContactPhone,
            Currency = request.Currency is null ? current.Currency : NormaliseCurrency(request.Currency),
            Timezone = request.Timezone ?? current.Timezone,
            FyStartMonth = request.FyStartMonth ?? current.FyStartMonth,
            LogoFileId = request.HasLogoFileId ? request.LogoFileId : current.LogoFileId,
        };
        if (next.LogoFileId != current.LogoFileId)
        {
            await EnsureLogoAsync(next.LogoFileId, cancellationToken);
        }

        company.Apply(next);
        await ThrowIfTakenAsync(company, cancellationToken);
        await SaveUniqueAsync(company, cancellationToken);
        return await GetAsync(companyId, cancellationToken);
    }

    /// <summary>Soft delete: the company is hidden and its users are signed out; the data stays until offboarding.</summary>
    public async Task DeleteAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var company = await FindOpenToChangeAsync(companyId, cancellationToken);
        company.Delete(_clock.UtcNow);
        await SaveAndEndSessionsAsync(companyId, UserSession.ReasonCompanyDeleted, cancellationToken, endLoginAs: true);
    }

    /// <summary>A company that exists and is not deleted; a deleted one is "not found" for every change.</summary>
    internal async Task<Company> FindChangeableAsync(Guid companyId, CancellationToken cancellationToken) =>
        await _db.Companies.FirstOrDefaultAsync(c => c.Id == companyId && c.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException();

    /// <summary><see cref="FindChangeableAsync"/> for a change that an open offboarding request refuses too.</summary>
    internal async Task<Company> FindOpenToChangeAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var company = await FindChangeableAsync(companyId, cancellationToken);
        await _db.EnsureNotOffboardingAsync(companyId, cancellationToken);
        return company;
    }

    /// <summary>
    /// Saves the pending company change and ends every session of its users, together or not at all. With
    /// <paramref name="endLoginAs"/> the Super Admin's 'login as' sessions of the company end too.
    /// </summary>
    internal async Task SaveAndEndSessionsAsync(
        Guid companyId, string reason, CancellationToken cancellationToken, Func<CancellationToken, Task>? alsoInTransaction = null,
        bool endLoginAs = false)
    {
        List<Guid> userIds;
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _db.SaveChangesAsync(cancellationToken);
            if (alsoInTransaction is not null)
            {
                await alsoInTransaction(cancellationToken);
            }

            userIds = await _db.Users.IgnoreQueryFilters().Where(u => u.CompanyId == companyId).Select(u => u.Id).ToListAsync(cancellationToken);
            await _revoker.RevokeAsync(Ending(), reason, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(Ending(), cancellationToken);

        Expression<Func<UserSession, bool>> Ending() =>
            s => userIds.Contains(s.UserId) || (endLoginAs && s.ImpersonatedCompanyId == companyId);
    }

    private static Gstin ParseGstin(string text) =>
        Gstin.Parse(text, out _) ?? throw new ValidationFailedException("gstin", "Enter a valid GSTIN.");

    private static string NormaliseEmail(string email) =>
        EmailAddress.Normalize(email) ?? throw new ValidationFailedException("contactEmail", "Enter a valid email address.");

    private static string NormaliseCurrency(string currency) => currency.ToUpperInvariant();

    private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>A logo is a platform file uploaded for that purpose (the Super Admin uploads it outside 'login as').</summary>
    private async Task EnsureLogoAsync(Guid? fileId, CancellationToken cancellationToken)
    {
        if (fileId is { } id && !await _db.Files.IgnoreQueryFilters()
                .AnyAsync(f => f.Id == id && f.CompanyId == null && f.Purpose == StoredFile.PurposeCompanyLogo, cancellationToken))
        {
            throw new ValidationFailedException("logoFileId", "Upload the logo first.");
        }
    }

    private async Task SaveUniqueAsync(Company company, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique indexes are the real guard against a number taken meanwhile.
            await ThrowIfTakenAsync(company, cancellationToken);
            throw;
        }
    }

    /// <summary>GSTIN and PAN are unique over all companies, soft-deleted ones included, until offboarding (TS-005 step 3).</summary>
    private async Task ThrowIfTakenAsync(Company company, CancellationToken cancellationToken)
    {
        // One read, so a company saved meanwhile cannot be missed by the GSTIN check and then reported for its PAN.
        var taken = await _db.Companies.AsNoTracking()
            .Where(c => c.Id != company.Id && c.PurgedAt == null && (c.Gstin == company.Gstin || c.Pan == company.Pan))
            .Select(c => c.Gstin)
            .ToListAsync(cancellationToken);
        if (taken.Contains(company.Gstin))
        {
            throw new ConflictException(CompanyProblemCodes.GstinTaken, "Another company already has this GSTIN.");
        }

        if (taken.Count > 0)
        {
            throw new ConflictException(CompanyProblemCodes.PanTaken, "Another company already has this PAN.");
        }
    }
}
