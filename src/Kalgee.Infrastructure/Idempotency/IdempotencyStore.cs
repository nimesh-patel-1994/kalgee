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
/// shortcut(BE-005): the record is completed in a write after the endpoint, not in the endpoint's own transaction; a crash
/// in between leaves the key in progress until it expires; upgrade when the first create service (WB-1.1.3) can pass an ambient transaction.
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

    public Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, CancellationToken cancellationToken) =>
        BeginAsync(userId, companyId, key, method, route, requestHash, retriesLeft: 1, cancellationToken);

    private async Task<IdempotencyDecision> BeginAsync(Guid userId, Guid? companyId, Guid key, string method, string route, byte[] requestHash, int retriesLeft, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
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
            return new IdempotencyDecision(IdempotencyOutcome.Started, record.Id, null, null);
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

            return await BeginAsync(userId, companyId, key, method, route, requestHash, retriesLeft - 1, cancellationToken);
        }

        if (existing.CompanyId != companyId || existing.Method != method || existing.Route != route || !existing.RequestHash.AsSpan().SequenceEqual(requestHash))
        {
            return new IdempotencyDecision(IdempotencyOutcome.Mismatch, existing.Id, null, null);
        }

        return existing.Status == IdempotencyKey.Completed
            ? new IdempotencyDecision(IdempotencyOutcome.Replay, existing.Id, existing.ResponseStatus, existing.ResponseBody)
            : new IdempotencyDecision(IdempotencyOutcome.InProgress, existing.Id, null, null);
    }

    public async Task CompleteAsync(Guid recordId, int responseStatus, string? responseBody, CancellationToken cancellationToken)
    {
        await _db.IdempotencyKeys.Where(k => k.Id == recordId).ExecuteUpdateAsync(
            s => s.SetProperty(k => k.Status, IdempotencyKey.Completed)
                .SetProperty(k => k.ResponseStatus, responseStatus)
                .SetProperty(k => k.ResponseBody, responseBody),
            cancellationToken);
    }

    public async Task ReleaseAsync(Guid recordId, CancellationToken cancellationToken)
    {
        await _db.IdempotencyKeys.Where(k => k.Id == recordId && k.Status == IdempotencyKey.InProgress).ExecuteDeleteAsync(cancellationToken);
    }
}
