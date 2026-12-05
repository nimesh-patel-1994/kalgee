using Kalgee.Application.Auth;
using Kalgee.Application.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.CompanySetup;

/// <summary>The inactivity timeout of a session: the company's own, else the platform's (TS-012 step 5, OQ-T1).</summary>
public interface IIdleTimeoutResolver
{
    /// <param name="companyId">The company of the session ('login as' included); null for the Super Admin.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task<int> GetMinutesAsync(Guid? companyId, CancellationToken cancellationToken);

    /// <summary>Forgets the cached value of the company, after a save.</summary>
    void Evict(Guid companyId);
}

/// <summary>Where the company overrides are remembered, for 60 s on this instance.</summary>
public interface IIdleTimeoutCache
{
    bool TryGet(Guid companyId, out int? minutes);

    void Store(Guid companyId, int? minutes);

    void Evict(Guid companyId);
}

[AllowCrossTenantQuery("Sign-in, refresh and the session check run before a tenant is known; the query names the one company of the session.")]
public sealed class IdleTimeoutResolver : IIdleTimeoutResolver
{
    private readonly IAppDbContext _db;
    private readonly IIdleTimeoutCache _cache;
    private readonly AuthOptions _options;

    public IdleTimeoutResolver(IAppDbContext db, IIdleTimeoutCache cache, IOptions<AuthOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<int> GetMinutesAsync(Guid? companyId, CancellationToken cancellationToken)
    {
        if (companyId is not { } company)
        {
            return _options.IdleTimeoutMinutes;
        }

        if (!_cache.TryGet(company, out var minutes))
        {
            minutes = await _db.CompanySettings.IgnoreQueryFilters()
                .Where(s => s.CompanyId == company)
                .Select(s => s.IdleTimeoutMinutes)
                .FirstOrDefaultAsync(cancellationToken);
            _cache.Store(company, minutes);
        }

        return minutes ?? _options.IdleTimeoutMinutes;
    }

    public void Evict(Guid companyId) => _cache.Evict(companyId);
}
