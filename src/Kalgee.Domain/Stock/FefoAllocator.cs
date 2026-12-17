namespace Kalgee.Domain.Stock;

/// <summary>A holding as the allocator sees it.</summary>
public sealed record FefoHolding(Guid Id, decimal Quantity, DateOnly? ExpiryDate, DateTimeOffset ReceivedAt, bool Available);

/// <summary>How much of one holding a request takes.</summary>
public sealed record AllocationLine(Guid HoldingId, decimal Quantity);

/// <summary>The lines of a request that can be met, or a shortfall with what is available.</summary>
public sealed record Allocation(decimal Requested, decimal Available, IReadOnlyList<AllocationLine> Lines)
{
    public bool Sufficient => Available >= Requested;
}

/// <summary>
/// First expiry, first out (REQ-033, TS-017): available holdings with stock, ordered by expiry (none last), then by when they came in,
/// then by id; a pinned holding is the only candidate. With <c>sellableOn</c> (sales, OQ-70) a holding that expired before that day
/// is not a candidate. Pure: the caller reads the holdings and holds the item lock.
/// </summary>
public static class FefoAllocator
{
    /// <summary>The FEFO order, the one place it is written: expiry (none last), then received at, then id.</summary>
    public static IComparer<FefoHolding> Order { get; } = Comparer<FefoHolding>.Create(Compare);

    /// <summary>Whether the holding's expiry day is before <paramref name="day"/>; expiring that day is not expired.</summary>
    public static bool IsExpired(DateOnly? expiryDate, DateOnly day) => expiryDate < day;

    public static Allocation Allocate(
        IEnumerable<FefoHolding> holdings, decimal requested, Guid? pinnedHoldingId = null, DateOnly? sellableOn = null)
    {
        ArgumentNullException.ThrowIfNull(holdings);
        if (requested <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requested), requested, "The quantity must be more than 0.");
        }

        var candidates = holdings
            .Where(h => h.Available && h.Quantity > 0 && (pinnedHoldingId is null || h.Id == pinnedHoldingId.Value))
            .Where(h => sellableOn is not { } day || !IsExpired(h.ExpiryDate, day))
            .Order(Order)
            .ToList();
        var available = candidates.Sum(h => h.Quantity);
        if (available < requested)
        {
            return new Allocation(requested, available, []);
        }

        var lines = new List<AllocationLine>();
        var remaining = requested;
        foreach (var holding in candidates.TakeWhile(_ => remaining > 0))
        {
            var take = Math.Min(holding.Quantity, remaining);
            lines.Add(new AllocationLine(holding.Id, take));
            remaining -= take;
        }

        return new Allocation(requested, available, lines);
    }

    private static int Compare(FefoHolding a, FefoHolding b)
    {
        var byExpiry = (a.ExpiryDate, b.ExpiryDate) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            ({ } x, { } y) => x.CompareTo(y),
        };
        if (byExpiry != 0)
        {
            return byExpiry;
        }

        var byReceived = a.ReceivedAt.CompareTo(b.ReceivedAt);
        return byReceived != 0 ? byReceived : a.Id.CompareTo(b.Id);
    }
}
