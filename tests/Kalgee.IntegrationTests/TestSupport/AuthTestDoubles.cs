using System.Collections.Concurrent;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Infrastructure.Security;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>Keeps every email the API asked to send, instead of handing it to the SMTP queue.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> Sent => [.. _sent];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }
}

/// <summary>The real Argon2id hasher that counts password checks and lets a test act while a request is inside a check or a hash.</summary>
public sealed class HookedPasswordHasher : IPasswordHasher
{
    private readonly Argon2idPasswordHasher _inner = new();
    private int _verifications;

    public int Verifications => _verifications;

    /// <summary>Runs before each check, with the password being checked.</summary>
    public Action<string>? BeforeVerify { get; set; }

    /// <summary>Runs before each new hash, with the password being hashed.</summary>
    public Action<string>? BeforeHash { get; set; }

    public string Hash(string password)
    {
        BeforeHash?.Invoke(password);
        return _inner.Hash(password);
    }

    public bool Verify(string password, string hash, out bool needsRehash)
    {
        Interlocked.Increment(ref _verifications);
        BeforeVerify?.Invoke(password);
        return _inner.Verify(password, hash, out needsRehash);
    }

    public void VerifyDummy(string password)
    {
        Interlocked.Increment(ref _verifications);
        _inner.VerifyDummy(password);
    }
}

/// <summary>Holds a caller of a hook until the test releases it.</summary>
public sealed class Gate : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _released = new();

    /// <summary>Completes when a caller is waiting at the gate.</summary>
    public Task Entered => _entered.Task.WaitAsync(Limit);

    public void Wait()
    {
        _entered.TrySetResult();
        if (!_released.Wait(Limit))
        {
            throw new TimeoutException("The test did not release the gate.");
        }
    }

    public void Release() => _released.Set();

    public void Dispose() => _released.Dispose();
}

/// <summary>
/// Gives the header-based stand-in principals of <see cref="TestAuthStartupFilter"/> a live session (their session id is their
/// user id); every other session goes to the real cache and database.
/// </summary>
public sealed class StandInSessionCache : ISessionCache
{
    private readonly ISessionCache _inner;
    private readonly ConcurrentDictionary<Guid, bool> _standIns;
    private readonly IClock _clock;

    public StandInSessionCache(ISessionCache inner, ConcurrentDictionary<Guid, bool> standIns, IClock clock)
    {
        _inner = inner;
        _standIns = standIns;
        _clock = clock;
    }

    public bool TryGet(Guid sessionId, out SessionSnapshot? snapshot)
    {
        if (!_standIns.ContainsKey(sessionId))
        {
            return _inner.TryGet(sessionId, out snapshot);
        }

        snapshot = new SessionSnapshot(sessionId, _clock.UtcNow, null, false);
        return true;
    }

    public void Store(Guid sessionId, SessionSnapshot snapshot) => _inner.Store(sessionId, snapshot);

    public void Evict(Guid sessionId) => _inner.Evict(sessionId);
}
