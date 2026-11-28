using System.Net;

using Kalgee.Domain.Users;

namespace Kalgee.Application.Auth;

/// <summary>Argon2id password hashing in PHC string format (SEC-BE-001).</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    /// <param name="password">The password to check.</param>
    /// <param name="hash">The stored PHC string.</param>
    /// <param name="needsRehash">True when the hash was made with other parameters than the current ones.</param>
    bool Verify(string password, string hash, out bool needsRehash);

    /// <summary>Spends the same time as a real verification, so an unknown identifier answers as slowly as a wrong password.</summary>
    void VerifyDummy(string password);
}

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Issues the JWT access token (SEC-BE-003).</summary>
public interface ITokenService
{
    AccessToken Create(User user, Guid sessionId, DateTimeOffset now);
}

/// <summary>A random token handed to the client once, and the SHA-256 hash that is stored instead of it.</summary>
#pragma warning disable CA1819 // hash bytes are stored as bytea
public sealed record SecretToken(string Value, byte[] Hash);
#pragma warning restore CA1819

/// <summary>Creates and hashes refresh tokens; reset and invite link tokens use the same format (SEC-BE-004, SEC-BE-005).</summary>
public interface IRefreshTokenService
{
    SecretToken Create();

    byte[] Hash(string token);
}

/// <summary>Failure counter for identifiers that match no user, so lockout answers do not reveal which accounts exist (SEC-BE-002).</summary>
public interface ILoginAttemptTracker
{
    /// <summary>In one step: refuses a locked identifier, otherwise counts the attempt as a failure.</summary>
    /// <param name="identifierKey">The normalised identifier.</param>
    /// <param name="now">The server time.</param>
    /// <param name="lockedNow">True when this call started the lock.</param>
    /// <returns>Seconds left of an existing lock (nothing counted), 0 when the attempt was counted.</returns>
    int TryRegisterAttempt(string identifierKey, DateTimeOffset now, out bool lockedNow);
}

/// <summary>Records a security event without passwords, tokens or full identifiers (SEC-005, SEC-006).</summary>
public interface ISecurityEventWriter
{
    void Write(string securityEvent, Guid? userId, Guid? companyId, Guid? sessionId = null, string? maskedIdentifier = null);
}

public sealed record SessionSnapshot(Guid UserId, DateTimeOffset LastActivityAt, DateTimeOffset? RefreshExpiresAt, bool Revoked);

/// <summary>Short-lived cache of session state for the per-request check (15 s, evicted on revocation).</summary>
public interface ISessionCache
{
    bool TryGet(Guid sessionId, out SessionSnapshot? snapshot);

    void Store(Guid sessionId, SessionSnapshot snapshot);

    void Evict(Guid sessionId);
}

/// <summary>What the API knows about the calling device, stored on the session for security review only.</summary>
public sealed record ClientInfo(string? UserAgent, IPAddress? IpAddress);
