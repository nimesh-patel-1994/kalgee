using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Auth;

/// <summary>The lockout rules on the user row, shared by sign-in and the password services (SEC-BE-002).</summary>
internal static class AccountLockout
{
    // High enough that a burst of parallel attempts (at most 5 are counted before the lock) does not end in a version conflict.
    private const int SaveAttempts = 12;

    /// <summary>
    /// Counts the attempt as a failure BEFORE the password is checked, so parallel requests cannot get more than 5 checks.
    /// The write is conditional on the row version and on the account not being locked; a locked account gets 429.
    /// A proven password clears the count afterwards.
    /// </summary>
    /// <returns>The end of the lock when this attempt started it, otherwise null.</returns>
    public static async Task<DateTimeOffset?> RecordAttemptAsync(this IAppDbContext db, User user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lockedNow = false;
        await db.SaveUserAsync(
            user,
            u =>
            {
                ThrowIfLocked(u.LockoutSecondsLeft(now));
                lockedNow = u.RegisterFailedLogin(now);
            },
            cancellationToken);
        // Read back what is stored (database precision), so the lock can be recognised later as this attempt's own.
        await db.Entry(user).ReloadAsync(cancellationToken);
        return lockedNow ? user.LockoutUntil : null;
    }

    /// <summary>Applies a change to the user row; when another request changed the row meanwhile, reloads and applies it again.</summary>
    public static async Task SaveUserAsync(this IAppDbContext db, User user, Action<User> change, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            change(user);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < SaveAttempts)
            {
                await db.Entry(user).ReloadAsync(cancellationToken);
            }
        }
    }

    /// <summary>A lock that another attempt started is never cleared: the request is refused instead.</summary>
    public static void ThrowIfLockedByOthers(User user, DateTimeOffset? ownLock, DateTimeOffset now)
    {
        if (user.LockoutUntil != ownLock)
        {
            ThrowIfLocked(user.LockoutSecondsLeft(now));
        }
    }

    public static void ThrowIfLocked(int secondsLeft)
    {
        if (secondsLeft > 0)
        {
            throw new TooManyRequestsException(AuthProblemCodes.LoginLocked, "Too many failed attempts. Try again later.", secondsLeft);
        }
    }
}
