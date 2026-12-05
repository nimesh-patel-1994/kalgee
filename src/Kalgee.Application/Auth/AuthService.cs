using Kalgee.Application.Audit;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Companies;
using Kalgee.Application.CompanySetup;
using Kalgee.Application.Profile;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Auth;

/// <summary>Sign-in and refresh-token rotation (TS-002 steps 3 to 5).</summary>
[AllowCrossTenantQuery("Sign-in and refresh look a user up by identifier or session before any tenant is known (TS-002 step 3).")]
public sealed class AuthService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly IPasswordHasher _hasher;
    private readonly ITokenService _tokens;
    private readonly IRefreshTokenService _refreshTokens;
    private readonly ILoginAttemptTracker _unknownIdentifiers;
    private readonly IAuditWriter _events;
    private readonly SessionRevoker _revoker;
    private readonly IIdleTimeoutResolver _idleTimeout;

    public AuthService(
        IAppDbContext db,
        IClock clock,
        IPasswordHasher hasher,
        ITokenService tokens,
        IRefreshTokenService refreshTokens,
        ILoginAttemptTracker unknownIdentifiers,
        IAuditWriter events,
        SessionRevoker revoker,
        IIdleTimeoutResolver idleTimeout)
    {
        _db = db;
        _clock = clock;
        _hasher = hasher;
        _tokens = tokens;
        _refreshTokens = refreshTokens;
        _unknownIdentifiers = unknownIdentifiers;
        _events = events;
        _revoker = revoker;
        _idleTimeout = idleTimeout;
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(client);

        var now = _clock.UtcNow;
        var identifier = LoginIdentifier.Parse(request.Identifier);
        var user = await FindUserAsync(identifier, cancellationToken);
        if (user is null)
        {
            // Same answers and the same hashing cost as for a real account, so nothing reveals whether it exists.
            AccountLockout.ThrowIfLocked(_unknownIdentifiers.TryRegisterAttempt(identifier.Key, now, out var lockedNow));
            _hasher.VerifyDummy(request.Password);
            await WriteFailureAsync(null, null, identifier.Masked, lockedNow, cancellationToken);
            throw InvalidCredentials();
        }

        // Counted before the password is checked; 429 when the account is locked.
        // shortcut(BE-008): more than 5 simultaneous correct logins of one account can get 429, as each counts as a failure
        // until proven; upgrade if real clients sign in to one account in bursts.
        var ownLock = await _db.RecordAttemptAsync(user, now, cancellationToken);

        var needsRehash = false;
        var verified = false;
        if (user.PasswordHash is null)
        {
            _hasher.VerifyDummy(request.Password);
        }
        else
        {
            verified = _hasher.Verify(request.Password, user.PasswordHash, out needsRehash);
        }

        if (!verified)
        {
            await WriteFailureAsync(user.Id, user.CompanyId, identifier.Masked, ownLock is not null, cancellationToken);
            throw InvalidCredentials();
        }

        // Only after the password was proven, so these answers cannot be used to find accounts.
        var inactive = user.Status != UserStatus.Active;
        if (inactive || (user.CompanyId is { } company && await _db.IsCompanyBlockedAsync(company, cancellationToken)))
        {
            await _db.SaveUserAsync(
                user,
                u =>
                {
                    AccountLockout.ThrowIfLockedByOthers(u, ownLock, now);
                    u.ClearFailedLogins();
                },
                cancellationToken);
            throw inactive ? AccountInactive() : CompanySuspended();
        }

        var refresh = _refreshTokens.Create();
        var device = request.Device;
        var session = new UserSession(user.Id, user.CompanyId, device.Name.Trim(), device.Platform, now)
        {
            AppVersion = device.AppVersion,
            UserAgent = client.UserAgent is { Length: > 512 } agent ? agent[..512] : client.UserAgent,
            IpAddress = client.IpAddress,
        };
        session.SetRefreshToken(refresh.Hash, now + AuthOptions.RefreshTokenLifetime);
        var pushToken = !string.IsNullOrEmpty(device.PushToken) && device.PushProvider is not null ? device.PushToken : null;
        if (pushToken is not null)
        {
            session.SetPushToken(pushToken, device.PushProvider!.Value, now);
        }

        _db.UserSessions.Add(session);
        var verifiedHash = user.PasswordHash;
        var verifiedChangedAt = user.PasswordChangedAt;
        var newHash = needsRehash ? _hasher.Hash(request.Password) : null;
        await UniqueViolationRetry.RunAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            if (pushToken is not null)
            {
                // One device holds a push token once: take it from any other active session first.
                await _db.UserSessions.Where(s => s.PushToken == pushToken && s.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PushToken, (string?)null).SetProperty(x => x.PushProvider, (PushProvider?)null), cancellationToken);
            }

            await _db.SaveUserAsync(
                user,
                u =>
                {
                    AccountLockout.ThrowIfLockedByOthers(u, ownLock, now);
                    // A reset or change that committed since the check: the proven password is the old one. Not compared by
                    // hash, which a rehash has already replaced in memory when a unique violation repeats this write.
                    if (u.PasswordChangedAt != verifiedChangedAt)
                    {
                        throw InvalidCredentials();
                    }

                    if (u.Status != UserStatus.Active)
                    {
                        throw AccountInactive();
                    }

                    u.RegisterSuccessfulLogin(now);
                    // Never over a password that was replaced meanwhile.
                    if (newHash is not null && u.PasswordHash == verifiedHash)
                    {
                        u.UpgradePasswordHash(newHash);
                    }
                },
                cancellationToken);
            await _events.WriteAsync(
                new SecurityEvent(SecurityEvents.Login, user.Id, user.CompanyId) { SessionId = session.Id, MaskedIdentifier = identifier.Masked, Actor = user.RoleKind },
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        return await BuildResultAsync(user, session.Id, device.Platform, refresh.Value, session.RefreshExpiresAt!.Value, now, cancellationToken);
    }

    /// <param name="refreshToken">The token from the cookie (web) or the body (mobile).</param>
    /// <param name="fromCookie">True when it arrived in the web cookie.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<AuthResult> RefreshAsync(string refreshToken, bool fromCookie, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(refreshToken);

        var now = _clock.UtcNow;
        var hash = _refreshTokens.Hash(refreshToken);
        var session = await _db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, cancellationToken);
        if (session is null)
        {
            await HandleRotatedTokenAsync(hash, now, cancellationToken);
            throw RefreshTokenInvalid();
        }

        if (session.RevokedAt is not null)
        {
            throw SessionExpired();
        }

        // A web session's token is only accepted from the cookie, a mobile session's only from the body.
        if (fromCookie != (session.Platform == DevicePlatform.Web))
        {
            throw RefreshTokenInvalid();
        }

        if (session.RefreshExpiresAt is not { } expiresAt || expiresAt <= now)
        {
            await _revoker.RevokeAsync(s => s.Id == session.Id, UserSession.ReasonExpired, cancellationToken);
            throw RefreshTokenInvalid();
        }

        var idleMinutes = await _idleTimeout.GetMinutesAsync(session.CompanyId ?? session.ImpersonatedCompanyId, cancellationToken);
        if (session.LastActivityAt + TimeSpan.FromMinutes(idleMinutes) < now)
        {
            await _revoker.RevokeAsync(s => s.Id == session.Id, UserSession.ReasonIdleTimeout, cancellationToken);
            throw SessionExpired();
        }

        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.Id == session.UserId, cancellationToken)
            ?? throw RefreshTokenInvalid();
        if (user.Status != UserStatus.Active)
        {
            await _revoker.RevokeAsync(s => s.Id == session.Id, UserSession.ReasonUserInactive, cancellationToken);
            throw SessionExpired();
        }

        if (user.CompanyId is { } companyId && await _db.IsCompanyBlockedAsync(companyId, cancellationToken))
        {
            await _revoker.RevokeAsync(s => s.Id == session.Id, UserSession.ReasonCompanySuspended, cancellationToken);
            throw SessionExpired();
        }

        // Rotation is one conditional update: of two requests with the same token only one can win.
        var next = _refreshTokens.Create();
        var rotated = await _db.UserSessions
            .Where(s => s.Id == session.Id && s.RefreshTokenHash == hash && s.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.RefreshTokenHash, next.Hash)
                    .SetProperty(x => x.PreviousRefreshTokenHash, hash)
                    .SetProperty(x => x.RotatedAt, now)
                    .SetProperty(x => x.LastActivityAt, now),
                cancellationToken);
        if (rotated == 0)
        {
            throw RefreshRace();
        }

        return await BuildResultAsync(user, session.Id, session.Platform, next.Value, expiresAt, now, cancellationToken);
    }

    /// <summary>
    /// True when the token is the current one of a session that is revoked, expired or idle: it can never be used again. False
    /// for a rotated or unknown token, so that a newer cookie of the same browser is never taken for a dead one.
    /// </summary>
    public async Task<bool> IsEndedSessionTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(refreshToken);

        var now = _clock.UtcNow;
        var hash = _refreshTokens.Hash(refreshToken);
        var session = await _db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, cancellationToken);
        if (session is null)
        {
            return false;
        }

        var idleMinutes = await _idleTimeout.GetMinutesAsync(session.CompanyId ?? session.ImpersonatedCompanyId, cancellationToken);
        return session.RevokedAt is not null || session.RefreshExpiresAt <= now || session.LastActivityAt + TimeSpan.FromMinutes(idleMinutes) < now;
    }

    /// <summary>The token is not current: a token that was rotated away is a race (within 10 s) or a reuse that ends the session.</summary>
    private async Task HandleRotatedTokenAsync(byte[] hash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // shortcut(BE-008): only the immediately previous token is recognised as reuse, older ones just get 401; upgrade to a
        // history of used hashes if any token of the rotation chain must revoke the session.
        var previous = await _db.UserSessions.AsNoTracking()
            .Where(s => s.PreviousRefreshTokenHash == hash)
            .Select(s => new { s.Id, s.UserId, s.CompanyId, s.RotatedAt, s.RevokedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (previous is null || previous.RevokedAt is not null)
        {
            return;
        }

        if (previous.RotatedAt is { } rotatedAt && now - rotatedAt <= AuthOptions.RefreshRaceWindow)
        {
            throw RefreshRace();
        }

        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _revoker.RevokeAsync(s => s.Id == previous.Id, UserSession.ReasonRefreshReuse, cancellationToken);
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.RefreshReuse, previous.UserId, previous.CompanyId) { SessionId = previous.Id }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.Id == previous.Id, cancellationToken);
    }

    private async Task<User?> FindUserAsync(LoginIdentifier identifier, CancellationToken cancellationToken)
    {
        if (identifier.Email is { } email)
        {
            return await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        }

        return identifier.Mobile is { } mobile
            ? await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Mobile == mobile, cancellationToken)
            : null;
    }

    private async Task<AuthResult> BuildResultAsync(User user, Guid sessionId, DevicePlatform platform, string refreshToken, DateTimeOffset refreshExpiresAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isWeb = platform == DevicePlatform.Web;
        var access = _tokens.Create(user, sessionId, now);
        var me = await MeBuilder.BuildAsync(_db, user, cancellationToken);
        var response = new TokenResponseDto(access.Value, access.ExpiresAt, sessionId, await _idleTimeout.GetMinutesAsync(user.CompanyId, cancellationToken), me)
        {
            RefreshToken = isWeb ? null : refreshToken,
            RefreshTokenExpiresAt = refreshExpiresAt,
        };
        return new AuthResult(response, refreshToken, refreshExpiresAt, isWeb);
    }

    private async Task WriteFailureAsync(Guid? userId, Guid? companyId, string maskedIdentifier, bool lockedNow, CancellationToken cancellationToken)
    {
        await _events.WriteAsync(new SecurityEvent(SecurityEvents.LoginFailed, userId, companyId) { MaskedIdentifier = maskedIdentifier }, cancellationToken);
        if (lockedNow)
        {
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.Lockout, userId, companyId) { MaskedIdentifier = maskedIdentifier }, cancellationToken);
        }
    }

    private static UnauthenticatedException InvalidCredentials() =>
        new(AuthProblemCodes.InvalidCredentials, "The email or mobile number, or the password, is not correct.");

    private static AccessRefusedException AccountInactive() =>
        new(AuthProblemCodes.AccountInactive, "This account is not active. Ask your administrator.");

    private static AccessRefusedException CompanySuspended() =>
        new(AuthProblemCodes.CompanySuspended, "The company account is suspended. Contact the platform administrator.");

    private static UnauthenticatedException RefreshTokenInvalid() =>
        new(AuthProblemCodes.RefreshTokenInvalid, "The refresh token is not valid. Sign in again.");

    private static UnauthenticatedException SessionExpired() =>
        new(AuthProblemCodes.SessionExpired, "The session has ended. Sign in again.");

    private static ConflictException RefreshRace() =>
        new(AuthProblemCodes.RefreshRace, "The refresh token was just rotated by another request. Retry once with the new token.");
}
