using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Devices;

/// <summary>Push token of the current device session (TS-002 step 8). Delivery itself is PH-5.</summary>
public sealed class DeviceService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public DeviceService(IAppDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    /// <summary>Stores the token on the current session and removes it from any other active session (index <c>ux_user_sessions_push_token</c>).</summary>
    public async Task RegisterPushTokenAsync(PushTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sessionId = RequireSessionId();
        var now = _clock.UtcNow;

        // A parallel request can give another session the same token between the two updates: then both are repeated.
        await UniqueViolationRetry.RunAsync(async () =>
        {
            await _db.UserSessions.Where(s => s.PushToken == request.Token && s.Id != sessionId && s.RevokedAt == null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.PushToken, (string?)null)
                        .SetProperty(x => x.PushProvider, (PushProvider?)null)
                        .SetProperty(x => x.PushTokenUpdatedAt, now),
                    cancellationToken);
            await _db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.PushToken, request.Token)
                        .SetProperty(x => x.PushProvider, (PushProvider?)request.Provider)
                        .SetProperty(x => x.PushTokenUpdatedAt, now),
                    cancellationToken);
        });
    }

    public async Task RemovePushTokenAsync(CancellationToken cancellationToken)
    {
        var sessionId = RequireSessionId();
        var now = _clock.UtcNow;
        await _db.UserSessions.Where(s => s.Id == sessionId && s.PushToken != null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PushToken, (string?)null)
                    .SetProperty(x => x.PushProvider, (PushProvider?)null)
                    .SetProperty(x => x.PushTokenUpdatedAt, now),
                cancellationToken);
    }

    private Guid RequireSessionId() =>
        _currentUser.SessionId ?? throw new UnauthenticatedException(AuthProblemCodes.Unauthenticated, "Sign in first.");
}
