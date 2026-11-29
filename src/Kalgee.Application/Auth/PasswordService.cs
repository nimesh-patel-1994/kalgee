using System.Net;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.Auth;

/// <summary>Forgot and reset password, invite links and change password (TS-002 steps 9 and 10).</summary>
[AllowCrossTenantQuery("Recovery looks a user up by identifier or link token before any tenant is known (TS-002 step 9).")]
public sealed class PasswordService
{
    private const string LinkPath = "/reset-password?token=";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IPasswordHasher _hasher;
    private readonly IRefreshTokenService _tokens;
    private readonly IEmailSender _email;
    private readonly SessionRevoker _revoker;
    private readonly IAuditWriter _events;
    private readonly AuthOptions _options;

    public PasswordService(
        IAppDbContext db,
        IClock clock,
        ICurrentUser currentUser,
        IPasswordHasher hasher,
        IRefreshTokenService tokens,
        IEmailSender email,
        SessionRevoker revoker,
        IAuditWriter events,
        IOptions<AuthOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _hasher = hasher;
        _tokens = tokens;
        _email = email;
        _revoker = revoker;
        _events = events;
        _options = options.Value;
    }

    /// <summary>Emails a reset link to a known active user; says nothing to the caller either way (no account enumeration).</summary>
    public async Task ForgotAsync(ForgotPasswordRequest request, IPAddress? requestedIp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // shortcut(BE-010): a known active user answers a few ms later (token writes, queueing the email), bounded by the rate
        // limits; upgrade by moving recovery to a background job if that difference must disappear.
        var identifier = LoginIdentifier.Parse(request.Identifier);
        var users = _db.Users.IgnoreQueryFilters().AsNoTracking();
        var user = identifier.Email is { } email ? await users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken)
            : identifier.Mobile is { } mobile ? await users.FirstOrDefaultAsync(u => u.Mobile == mobile, cancellationToken)
            : null;
        if (user is null || user.Status != UserStatus.Active)
        {
            return;
        }

        await IssueLinkAsync(user, PasswordTokenPurpose.Reset, EmailTemplate.PasswordReset, requestedIp, cancellationToken);
    }

    /// <summary>Emails the set-password link (72 hours) to an invited user; called when staff or a Company Admin is created.</summary>
    public async Task SendInviteAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException();
        if (user.Status != UserStatus.Invited)
        {
            throw new BusinessRuleException("user-not-invited", "Only an invited user can receive an invite link.");
        }

        await IssueLinkAsync(user, PasswordTokenPurpose.Invite, EmailTemplate.Invite, null, cancellationToken);
    }

    /// <summary>The link after the Super Admin removed the password: a new invite for a user who never signed up, else a reset link.</summary>
    public async Task SendNewPasswordLinkAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException();
        var invited = user.Status == UserStatus.Invited;
        await IssueLinkAsync(
            user,
            invited ? PasswordTokenPurpose.Invite : PasswordTokenPurpose.Reset,
            invited ? EmailTemplate.Invite : EmailTemplate.PasswordReset,
            null,
            cancellationToken);
    }

    /// <summary>Sets the password with a reset or invite token (single use), then ends every session of the user.</summary>
    public async Task ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = _clock.UtcNow;
        var hash = _tokens.Hash(request.Token);
        var token = await _db.PasswordResetTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (token is null || !token.IsUsable(now))
        {
            throw InvalidToken();
        }

        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        var expectedStatus = token.Purpose == PasswordTokenPurpose.Invite ? UserStatus.Invited : UserStatus.Active;
        if (user is null || user.Status != expectedStatus)
        {
            throw InvalidToken();
        }

        ThrowIfPasswordRefused(request.NewPassword, user);

        // Hashed before the transaction, so no row stays locked during the slow hash.
        var newHash = _hasher.Hash(request.NewPassword);
        // The link, the password and the sessions change together or not at all.
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Claiming the token is one conditional update, so two requests with the same link cannot both use it.
            var claimed = await _db.PasswordResetTokens.Where(t => t.Id == token.Id && t.UsedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);
            if (claimed == 0)
            {
                throw InvalidToken();
            }

            await _db.SaveUserAsync(
                user,
                u =>
                {
                    if (u.Status != expectedStatus)
                    {
                        throw InvalidToken();
                    }

                    u.SetPassword(newHash, now, activateInvited: token.Purpose == PasswordTokenPurpose.Invite);
                },
                cancellationToken);
            await _revoker.RevokeAsync(s => s.UserId == user.Id, UserSession.ReasonPasswordReset, cancellationToken);
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.PasswordReset, user.Id, user.CompanyId) { Actor = user.RoleKind }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.UserId == user.Id, cancellationToken);
    }

    /// <summary>Changes the own password; a wrong current password counts towards the lock. Every other session ends.</summary>
    public async Task ChangeAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = _clock.UtcNow;
        var userId = _currentUser.UserId ?? throw new UnauthenticatedException(AuthProblemCodes.Unauthenticated, "Sign in first.");
        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new UnauthenticatedException(AuthProblemCodes.Unauthenticated, "Sign in first.");

        // Counted before the password is checked, as at sign-in.
        var ownLock = await _db.RecordAttemptAsync(user, now, cancellationToken);
        var verifiedHash = user.PasswordHash;
        // Read with the hash, before any reload. A sign-in may rehash the same password meanwhile; only a real change moves this.
        var verifiedChangedAt = user.PasswordChangedAt;
        if (verifiedHash is null || !_hasher.Verify(request.CurrentPassword, verifiedHash, out _))
        {
            if (ownLock is not null)
            {
                await _events.WriteAsync(new SecurityEvent(SecurityEvents.Lockout, user.Id, user.CompanyId) { SessionId = _currentUser.SessionId }, cancellationToken);
            }

            throw CurrentPasswordWrong();
        }

        await _db.SaveUserAsync(
            user,
            u =>
            {
                AccountLockout.ThrowIfLockedByOthers(u, ownLock, now);
                u.ClearFailedLogins();
            },
            cancellationToken);

        ThrowIfPasswordRefused(request.NewPassword, user);
        var newHash = _hasher.Hash(request.NewPassword);
        var currentSessionId = _currentUser.SessionId;
        // The password and the other sessions change together or not at all.
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _db.SaveUserAsync(
                user,
                u =>
                {
                    AccountLockout.ThrowIfLockedByOthers(u, null, now);
                    if (u.PasswordChangedAt != verifiedChangedAt)
                    {
                        // Replaced meanwhile (reset or another change): the proven password is no longer the current one.
                        throw CurrentPasswordWrong();
                    }

                    u.SetPassword(newHash, now);
                },
                cancellationToken);
            await _revoker.RevokeAsync(s => s.UserId == user.Id && s.Id != currentSessionId, UserSession.ReasonPasswordChanged, cancellationToken);
            await _events.WriteAsync(new SecurityEvent(SecurityEvents.PasswordChanged, user.Id, user.CompanyId) { SessionId = currentSessionId }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Again after the commit: a request during the transaction may have cached the old session state.
        await _revoker.EvictAsync(s => s.UserId == user.Id && s.Id != currentSessionId, cancellationToken);
    }

    private async Task IssueLinkAsync(User user, PasswordTokenPurpose purpose, EmailTemplate template, IPAddress? requestedIp, CancellationToken cancellationToken)
    {
        if (_options.AdminBaseUrl is not { IsAbsoluteUri: true } adminBaseUrl)
        {
            throw new InvalidOperationException("Auth:AdminBaseUrl is not configured; reset and invite links cannot be built.");
        }

        var now = _clock.UtcNow;
        // Earlier unused links of this user stop working (index ix_password_reset_tokens_user_open).
        await _db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

        var secret = _tokens.Create();
        _db.PasswordResetTokens.Add(new PasswordResetToken(user.Id, purpose, secret.Hash, now, requestedIp));
        await _db.SaveChangesAsync(cancellationToken);

        var link = new Uri(adminBaseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/') + LinkPath + Uri.EscapeDataString(secret.Value));
        await _email.SendAsync(new EmailMessage(user.Email, user.FullName, template, link), cancellationToken);
    }

    private static void ThrowIfPasswordRefused(string newPassword, User user)
    {
        if (PasswordPolicy.Check(newPassword, user.Email, user.Mobile) is { } reason)
        {
            throw new ValidationFailedException("newPassword", reason);
        }
    }

    private static BusinessRuleException CurrentPasswordWrong() =>
        new(AuthProblemCodes.InvalidCurrentPassword, "The current password is not correct.");

    private static InvalidRequestException InvalidToken() =>
        new(AuthProblemCodes.InvalidResetToken, "This link is not valid any more. Request a new one.");
}
