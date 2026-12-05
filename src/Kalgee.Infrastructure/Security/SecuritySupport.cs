using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Auth;
using Kalgee.Application.CompanySetup;
using Kalgee.Domain.Users;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure.Security;

/// <summary>
/// Failure counter for identifiers that match no user, with the same rule as real accounts (5 failures, 15 minutes), so the
/// lockout answer does not reveal which accounts exist (SEC-BE-002).
/// shortcut(BE-008): kept in the memory of this instance; move to a shared store when the API runs on more than one instance (SD-010).
/// </summary>
public sealed class UnknownIdentifierLockout : ILoginAttemptTracker
{
    private readonly IMemoryCache _cache;
    private readonly Lock _gate = new();

    public UnknownIdentifierLockout(IMemoryCache cache)
    {
        _cache = cache;
    }

    public int TryRegisterAttempt(string identifierKey, DateTimeOffset now, out bool lockedNow)
    {
        var key = CacheKey(identifierKey);
        lock (_gate)
        {
            _cache.TryGetValue(key, out Attempts? existing);
            if (existing?.LockedUntil is { } until && until > now)
            {
                lockedNow = false;
                return Math.Max(1, (int)Math.Ceiling((until - now).TotalSeconds));
            }

            // As User.RegisterFailedLogin: start again after an expired lock or a quiet period of the lock duration.
            var startAgain = existing is null || existing.LockedUntil is not null || existing.LastFailureAt <= now - User.LockoutDuration;
            var count = startAgain ? 1 : existing!.Count + 1;
            lockedNow = count >= User.MaxFailedLogins;
            // Entries leave the cache after the lock duration without a new failure; the login rate limit bounds how many exist.
            _cache.Set(key, new Attempts(count, lockedNow ? now + User.LockoutDuration : null, now), User.LockoutDuration);
            return 0;
        }
    }

    // The identifier itself is not kept in memory, only its hash.
    private static string CacheKey(string identifierKey) =>
        "unknown-login:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifierKey)));

    private sealed record Attempts(int Count, DateTimeOffset? LockedUntil, DateTimeOffset LastFailureAt);
}

/// <summary>Session state for the per-request check, kept 15 seconds and evicted on revocation (TS-002 step 6).</summary>
public sealed class MemorySessionCache : ISessionCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(15);

    private readonly IMemoryCache _cache;

    public MemorySessionCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public bool TryGet(Guid sessionId, out SessionSnapshot? snapshot) => _cache.TryGetValue(CacheKey(sessionId), out snapshot);

    public void Store(Guid sessionId, SessionSnapshot snapshot) => _cache.Set(CacheKey(sessionId), snapshot, Lifetime);

    public void Evict(Guid sessionId) => _cache.Remove(CacheKey(sessionId));

    private static string CacheKey(Guid sessionId) => "session:" + sessionId.ToString("N");
}

/// <summary>The company idle timeouts for 60 s (TS-012 step 5).</summary>
public sealed class MemoryIdleTimeoutCache : IIdleTimeoutCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly IMemoryCache _cache;

    public MemoryIdleTimeoutCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public bool TryGet(Guid companyId, out int? minutes) => _cache.TryGetValue(CacheKey(companyId), out minutes);

    public void Store(Guid companyId, int? minutes) => _cache.Set(CacheKey(companyId), minutes, Lifetime);

    public void Evict(Guid companyId) => _cache.Remove(CacheKey(companyId));

    private static string CacheKey(Guid companyId) => $"idle-timeout:{companyId}";
}
