using Kalgee.Application.Common;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using Npgsql;

namespace Kalgee.Infrastructure.Idempotency;

/// <summary>
/// EF Core store for <c>idempotency_keys</c>. The unique index on (user_id, key) decides a race: the loser of the insert
/// reads the winner's row (in progress, replay or mismatch).
/// Posting routes complete the record in their own transaction (<c>IIdempotencyContext</c>) and may take over a stale one (BE-052).
/// shortcut(BE-005): other routes complete the record in a write after the endpoint, not in the endpoint's own transaction; a crash
/// in between leaves the key in progress until it expires; upgrade a route by completing its key in its transaction as the postings do.
/// </summary>
public sealed class IdempotencyStore : IIdempotencyStore
{
    private const string UniqueViolation = "23505";

    private readonly AppDbContext _db;
    private readonly IClock _clock;
    private readonly IdempotencyOptions _options;

    public IdempotencyStore(AppDbContext db, IClock clock, IOptions<IdempotencyOptions> options)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
    }

    public Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, bool allowTakeover, CancellationToken cancellationToken) =>
        BeginAsync(userId, companyId, key, method, route, requestHash, allowTakeover, retriesLeft: 1, cancellationToken);

    private async Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, bool allowTakeover, int retriesLeft, CancellationToken cancellationToken)
    {
        var now = ToMicroseconds(_clock.UtcNow);
        var record = new IdempotencyKey
        {
            UserId = userId,
            Key = key,
            CompanyId = companyId,
            Method = method,
            Route = route,
            RequestHash = requestHash,
            Status = IdempotencyKey.InProgress,
            CreatedAt = now,
            ExpiresAt = now.AddDays(_options.RetentionDays),
        };

        _db.IdempotencyKeys.Add(record);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            _db.Entry(record).State = EntityState.Detached;
            return new IdempotencyDecision(IdempotencyOutcome.Started, record.Id, null, null, now);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            _db.Entry(record).State = EntityState.Detached;
        }

        var existing = await _db.IdempotencyKeys.AsNoTracking()
            .FirstOrDefaultAsync(k => k.UserId == userId && k.Key == key, cancellationToken);

        if (existing is null || existing.ExpiresAt <= now)
        {
            // The winner released its key (failed request) before we could read it, or the old record expired but is not
            // cleaned up yet: remove it and start again, once. A second miss is a live race, so the client retries (409).
            if (retriesLeft == 0)
            {
                return new IdempotencyDecision(IdempotencyOutcome.InProgress, existing?.Id ?? Guid.Empty, null, null);
            }

            if (existing is not null)
            {
                await _db.IdempotencyKeys.Where(k => k.Id == existing.Id).ExecuteDeleteAsync(cancellationToken);
            }

            return await BeginAsync(userId, companyId, key, method, route, requestHash, allowTakeover, retriesLeft - 1, cancellationToken);
        }

        if (existing.CompanyId != companyId || existing.Method != method || existing.Route != route || !existing.RequestHash.AsSpan().SequenceEqual(requestHash))
        {
            return new IdempotencyDecision(IdempotencyOutcome.Mismatch, existing.Id, null, null);
        }

        if (existing.Status == IdempotencyKey.Completed)
        {
            return new IdempotencyDecision(IdempotencyOutcome.Replay, existing.Id, existing.ResponseStatus, existing.ResponseBody);
        }

        // The same user, key and request: a posting that completes its key in its own transaction left no commit behind, so after
        // the wait the retry takes the record over. The condition on created_at lets only one retry win.
        if (allowTakeover && existing.CreatedAt <= now - IIdempotencyStore.TakeoverAfter
            && await _db.IdempotencyKeys
                .Where(k => k.Id == existing.Id && k.Status == IdempotencyKey.InProgress && k.CreatedAt == existing.CreatedAt)
                .ExecuteUpdateAsync(s => s.SetProperty(k => k.CreatedAt, now), cancellationToken) == 1)
        {
            return new IdempotencyDecision(IdempotencyOutcome.Started, existing.Id, null, null, now);
        }

        return new IdempotencyDecision(IdempotencyOutcome.InProgress, existing.Id, null, null);
    }

    public async Task<bool> CompleteAsync(Guid recordId, DateTimeOffset lease, int responseStatus, string? responseBody, CancellationToken cancellationToken) =>
        await Held(recordId, lease).ExecuteUpdateAsync(
            s => s.SetProperty(k => k.Status, IdempotencyKey.Completed)
                .SetProperty(k => k.ResponseStatus, responseStatus)
                .SetProperty(k => k.ResponseBody, responseBody),
            cancellationToken) == 1;

    public async Task ReleaseAsync(Guid recordId, DateTimeOffset lease, CancellationToken cancellationToken) =>
        await Held(recordId, lease).ExecuteDeleteAsync(cancellationToken);

    /// <summary>The record while it is unfinished and still holds this request's lease.</summary>
    private IQueryable<IdempotencyKey> Held(Guid recordId, DateTimeOffset lease) =>
        _db.IdempotencyKeys.Where(k => k.Id == recordId && k.Status == IdempotencyKey.InProgress && k.CreatedAt == lease);

    /// <summary>PostgreSQL keeps microseconds; the lease is compared with what was stored.</summary>
    private static DateTimeOffset ToMicroseconds(DateTimeOffset value) => value.AddTicks(-(value.Ticks % 10));
}
