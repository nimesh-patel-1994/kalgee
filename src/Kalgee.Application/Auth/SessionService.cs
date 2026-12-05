using System.Linq.Expressions;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.CompanySetup;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Auth;

/// <summary>Device sessions of the signed-in user: per-request check, list, log out one, the current or all (TS-002 steps 6 and 7).</summary>
public sealed class SessionService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly ISessionCache _cache;
    private readonly SessionRevoker _revoker;
    private readonly IAuditWriter _events;
    private readonly IIdleTimeoutResolver _idleTimeout;

    public SessionService(IAppDbContext db, IClock clock, ICurrentUser currentUser, ISessionCache cache, SessionRevoker revoker, IAuditWriter events, IIdleTimeoutResolver idleTimeout)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _cache = cache;
        _revoker = revoker;
        _events = events;
        _idleTimeout = idleTimeout;
    }

    /// <summary>
    /// The check behind every authenticated request: false when the session is unknown, revoked, past its absolute lifetime
    /// or idle for longer than the timeout (it is then revoked). Activity is written at most once per minute.
    /// </summary>
    /// <param name="sessionId">The session of the access token.</param>
    /// <param name="userId">The user of the access token.</param>
    /// <param name="recordActivity">False on anonymous endpoints (health poll, refresh): such a call is not user activity.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<bool> ValidateAsync(Guid sessionId, Guid userId, bool recordActivity, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        if (!_cache.TryGet(sessionId, out var snapshot) || snapshot is null)
        {
            // A session of a suspended or deleted company counts as revoked, also one created while the suspension was saved.
            // So does a 'login as' of a deleted company or one being offboarded; a suspended one may be entered (TS-006).
            snapshot = await _db.UserSessions.AsNoTracking()
                .Where(s => s.Id == sessionId)
                .Select(s => new SessionSnapshot(
                    s.UserId,
                    s.LastActivityAt,
                    s.RefreshExpiresAt,
                    s.RevokedAt != null
                        || _db.Companies.Any(c => c.Id == s.CompanyId && (c.Status == CompanyStatus.Suspended || c.DeletedAt != null))
                        || _db.Companies.Any(c => c.Id == s.ImpersonatedCompanyId && c.DeletedAt != null)
                        || _db.OffboardingRequests.Any(o => o.CompanyId == s.ImpersonatedCompanyId
                            && o.Status != OffboardingStatus.Deleted && o.Status != OffboardingStatus.Cancelled),
                    s.CompanyId ?? s.ImpersonatedCompanyId))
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

        if (snapshot.LastActivityAt + TimeSpan.FromMinutes(await _idleTimeout.GetMinutesAsync(snapshot.CompanyId, cancellationToken)) < now)
        {
            await _revoker.RevokeAsync(s => s.Id == sessionId, UserSession.ReasonIdleTimeout, cancellationToken);
            return false;
        }

        if (snapshot.RefreshExpiresAt is { } expiresAt && expiresAt <= now)
        {
            await _revoker.RevokeAsync(s => s.Id == sessionId, UserSession.ReasonExpired, cancellationToken);
            return false;
        }

        if (recordActivity && now - snapshot.LastActivityAt >= AuthOptions.ActivityWriteInterval)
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
    public Task RevokeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        return EndAsync(s => s.Id == sessionId && s.UserId == userId, UserSession.ReasonRevokedByUser, SecurityEvents.Logout, userId, sessionId, mustExist: true, cancellationToken);
    }

    public Task LogoutAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        var sessionId = _currentUser.SessionId ?? throw NotSignedIn();
        return EndAsync(s => s.Id == sessionId && s.UserId == userId, UserSession.ReasonLogout, SecurityEvents.Logout, userId, sessionId, mustExist: false, cancellationToken);
    }

    public Task LogoutAllAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUserId();
        return EndAsync(s => s.UserId == userId, UserSession.ReasonLogoutAll, SecurityEvents.LogoutAll, userId, _currentUser.SessionId, mustExist: false, cancellationToken);
    }

    /// <summary>The revocation and its security event are stored together (SEC-005).</summary>
    private async Task EndAsync(
        Expression<Func<UserSession, bool>> which,
        string reason,
        string securityEvent,
        Guid userId,
        Guid? sessionId,
        bool mustExist,
        CancellationToken cancellationToken)
    {
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (await _revoker.RevokeAsync(which, reason, cancellationToken) == 0 && mustExist)
            {
                throw new NotFoundException();
            }

            // The writer takes the company from the request.
            await _events.WriteAsync(new SecurityEvent(securityEvent, userId, null) { SessionId = sessionId }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(which, cancellationToken);
    }

    private Guid RequireUserId() => _currentUser.UserId ?? throw NotSignedIn();

    private static UnauthenticatedException NotSignedIn() => new(AuthProblemCodes.Unauthenticated, "Sign in first.");
}
