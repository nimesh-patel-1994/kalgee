using System.Linq.Expressions;

using Kalgee.Application.Common;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Auth;

/// <summary>
/// The one place where sessions end (TS-002 step 7): sets <c>revoked_at</c> and the reason, removes the push token and
/// evicts the cached session state, so the next request with that session's access token gets 401.
/// </summary>
public sealed class SessionRevoker
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISessionCache _cache;

    public SessionRevoker(IAppDbContext db, IClock clock, ISessionCache cache)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
    }

    /// <summary>Revokes the still-active sessions that match; returns how many were revoked.</summary>
    public async Task<int> RevokeAsync(Expression<Func<UserSession, bool>> which, string reason, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var ids = await _db.UserSessions.Where(s => s.RevokedAt == null).Where(which).Select(s => s.Id).ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return 0;
        }

        var revoked = await _db.UserSessions
            .Where(s => ids.Contains(s.Id) && s.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.RevokeReason, reason)
                    .SetProperty(x => x.PushToken, (string?)null)
                    .SetProperty(x => x.PushProvider, (PushProvider?)null)
                    .SetProperty(x => x.PushTokenUpdatedAt, now),
                cancellationToken);
        foreach (var id in ids)
        {
            _cache.Evict(id);
        }

        return revoked;
    }

    /// <summary>Drops the cached state of the matching sessions, for a caller that revoked them inside a transaction.</summary>
    public async Task EvictAsync(Expression<Func<UserSession, bool>> which, CancellationToken cancellationToken)
    {
        foreach (var id in await _db.UserSessions.Where(which).Select(s => s.Id).ToListAsync(cancellationToken))
        {
            _cache.Evict(id);
        }
    }
}
