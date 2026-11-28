using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.Auth;

/// <summary>Device sessions of the signed-in user: per-request check, list, log out one, the current or all (TS-002 steps 6 and 7).</summary>
public sealed class SessionService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly ISessionCache _cache;
    private readonly SessionRevoker _revoker;
    private readonly ISecurityEventWriter _events;
    private readonly AuthOptions _options;

    public SessionService(IAppDbContext db, IClock clock, ICurrentUser currentUser, ISessionCache cache, SessionRevoker revoker, ISecurityEventWriter events, IOptions<AuthOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _cache = cache;
        _revoker = revoker;
        _events = events;
        _options = options.Value;
    }

    /// <summary>
    /// The check behind every authenticated request: false when the session is unknown, revoked, past its absolute lifetime
    /// or idle for longer than the timeout (it is then revoked). Activity is written at most once per minute.
    /// </summary>
    public async Task<bool> ValidateAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        if (!_cache.TryGet(sessionId, out var snapshot) || snapshot is null)
        {
            snapshot = await _db.UserSessions.AsNoTracking()
                .Where(s => s.Id == sessionId)
                .Select(s => new SessionSnapshot(s.UserId, s.LastActivityAt, s.RefreshExpiresAt, s.RevokedAt != null))
                .FirstOrDefaultAsync(cancellationToken);
            if (snapshot is null)
            {
                return false;
            }

            _cache.Store(sessionId, snapshot);
        }

        if (snapshot.Revoked || snapshot.UserId != userId)
        {
            return false;
        }

        if (snapshot.LastActivityAt + TimeSpan.FromMinutes(_options.IdleTimeoutMinutes) < now)
        {
            await _revoker.RevokeAsync(s => s.Id == sessionId, UserSession.ReasonIdleTimeout, cancellationToken);
            return false;
        }

        if (snapshot.RefreshExpiresAt is { } expiresAt && expiresAt <= now)
        {
            await _revoker.RevokeAsync(s => s.Id == sessionId, UserSession.ReasonExpired, cancellationToken);
            return false;
        }

        if (now - snapshot.LastActivityAt >= AuthOptions.ActivityWriteInterval)
        {
            var touched = await _db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastActivityAt, now), cancellationToken);
            if (touched == 0)
            {
                // Revoked by another request since the state was read.
                _cache.Evict(sessionId);
                return false;
            }

            _cache.Store(sessionId, snapshot with { LastActivityAt = now });
        }

        return true;
    }

    /// <summary>The user's active sessions, newest activity first (index <c>ix_user_sessions_user_active</c>).</summary>
    public async Task<PageResult<SessionDto>> ListAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var userId = RequireUserId();
        var currentSessionId = _currentUser.SessionId;
        var query = _db.UserSessions.AsNoTracking().Where(s => s.UserId == userId && s.RevokedAt == null);

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(s => s.LastActivityAt)
            .ThenBy(s => s.Id)
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(s => new SessionDto(s.Id, s.DeviceName, s.Platform, s.CreatedAt, s.LastActivityAt, s.Id == currentSessionId)
            {
                AppVersion = s.AppVersion,
                HasPushToken = s.PushToken != null,
            })
            .ToListAsync(cancellationToken);
        return PageResult<SessionDto>.From(items, request, total);
    }

    /// <summary>Logs out one device of the signed-in user; a session of anyone else is "not found".</summary>
    public async Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var revoked = await _revoker.RevokeAsync(s => s.Id == sessionId && s.UserId == userId, UserSession.ReasonRevokedByUser, cancellationToken);
        if (revoked == 0)
        {
            throw new NotFoundException();
        }

        _events.Write(SecurityEvents.Logout, userId, null, sessionId);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var sessionId = _currentUser.SessionId ?? throw NotSignedIn();
        await _revoker.RevokeAsync(s => s.Id == sessionId && s.UserId == userId, UserSession.ReasonLogout, cancellationToken);
        _events.Write(SecurityEvents.Logout, userId, null, sessionId);
    }

    public async Task LogoutAllAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        await _revoker.RevokeAsync(s => s.UserId == userId, UserSession.ReasonLogoutAll, cancellationToken);
        _events.Write(SecurityEvents.LogoutAll, userId, null, _currentUser.SessionId);
    }

    private Guid RequireUserId() => _currentUser.UserId ?? throw NotSignedIn();

    private static UnauthenticatedException NotSignedIn() => new(AuthProblemCodes.Unauthenticated, "Sign in first.");
}
