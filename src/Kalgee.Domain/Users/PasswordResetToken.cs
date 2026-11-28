using System.Net;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Users;

public enum PasswordTokenPurpose
{
    Reset,
    Invite,
}

/// <summary>A single-use link token (TS-002 step 9): stored only as a SHA-256 hash, 30 minutes (reset) or 72 hours (invite).</summary>
public sealed class PasswordResetToken : Entity
{
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromHours(72);

#pragma warning disable CA1819 // hash bytes are stored as bytea
    public PasswordResetToken(Guid userId, PasswordTokenPurpose purpose, byte[] tokenHash, DateTimeOffset createdAt, IPAddress? requestedIp)
    {
        UserId = userId;
        Purpose = purpose;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = createdAt + (purpose == PasswordTokenPurpose.Invite ? InviteLifetime : ResetLifetime);
        RequestedIp = requestedIp;
    }

    public Guid UserId { get; private set; }

    public PasswordTokenPurpose Purpose { get; private set; }

    public byte[] TokenHash { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public IPAddress? RequestedIp { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;
}
