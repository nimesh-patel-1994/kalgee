using Kalgee.Domain.Stock;

namespace Kalgee.UnitTests.Stock;

/// <summary>First expiry, first out: the order, the pin and the shortfall of an allocation (TS-017 MS-1.4 step 3, SD-106, AC WB-1.4.2 #1).</summary>
[Trait("Batch", "WB-1.4.2")]
[Trait("Scenario", "BE-T-107")]
public sealed class FefoAllocatorTests
{
    private static readonly DateTimeOffset Received = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static FefoHolding Holding(decimal quantity, DateOnly? expiry, DateTimeOffset? received = null, bool available = true, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), quantity, expiry, received ?? Received, available);

    [Fact]
    public void TheEarliestExpiryGoesFirst()
    {
        var late = Holding(10, new DateOnly(2027, 1, 20));
        var early = Holding(10, new DateOnly(2027, 1, 10));

        var allocation = FefoAllocator.Allocate([late, early], 5);

        Assert.True(allocation.Sufficient);
        Assert.Equal([new AllocationLine(early.Id, 5)], allocation.Lines);
        Assert.Equal((5m, 20m), (allocation.Requested, allocation.Available));
    }

    [Fact]
    public void AQuantityAboveOneHolding_TakesTheNextInOrder()
    {
        var late = Holding(10, new DateOnly(2027, 1, 20));
        var early = Holding(4, new DateOnly(2027, 1, 10));

        var allocation = FefoAllocator.Allocate([late, early], 6);

        Assert.Equal([new AllocationLine(early.Id, 4), new AllocationLine(late.Id, 2)], allocation.Lines);
    }

    [Fact]
    public void AHoldingWithoutExpiry_GoesLast()
    {
        var none = Holding(10, null);
        var dated = Holding(3, new DateOnly(2030, 1, 1));

        var allocation = FefoAllocator.Allocate([none, dated], 5);

        Assert.Equal([new AllocationLine(dated.Id, 3), new AllocationLine(none.Id, 2)], allocation.Lines);
    }

    [Fact]
    public void TheSameExpiry_GoesByReceivedAt_ThenById()
    {
        var expiry = new DateOnly(2027, 3, 1);
        var newer = Holding(1, expiry, Received.AddHours(1));
        var older = Holding(1, expiry, Received);
        var lowId = Holding(1, expiry, Received.AddHours(2), id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var highId = Holding(1, expiry, Received.AddHours(2), id: Guid.Parse("00000000-0000-0000-0000-000000000002"));

        var allocation = FefoAllocator.Allocate([highId, newer, lowId, older], 4);

        Assert.Equal([older.Id, newer.Id, lowId.Id, highId.Id], allocation.Lines.Select(l => l.HoldingId));
    }

    [Fact]
    public void BlockedAndEmptyHoldings_AreSkipped()
    {
        var blocked = Holding(10, new DateOnly(2027, 1, 1), available: false);
        var empty = Holding(0, new DateOnly(2027, 1, 2));
        var open = Holding(10, new DateOnly(2027, 1, 3));

        var allocation = FefoAllocator.Allocate([blocked, empty, open], 2);

        Assert.Equal([new AllocationLine(open.Id, 2)], allocation.Lines);
        Assert.Equal(10m, allocation.Available);
    }

    [Fact]
    public void APinnedHolding_IsTheOnlyOneUsed()
    {
        var early = Holding(10, new DateOnly(2027, 1, 10));
        var pinned = Holding(3, new DateOnly(2027, 6, 1));

        var allocation = FefoAllocator.Allocate([early, pinned], 3, pinned.Id);

        Assert.Equal([new AllocationLine(pinned.Id, 3)], allocation.Lines);
        Assert.Equal(3m, allocation.Available);

        var shortOfPin = FefoAllocator.Allocate([early, pinned], 4, pinned.Id);
        Assert.False(shortOfPin.Sufficient);
        Assert.Equal(3m, shortOfPin.Available);
    }

    [Fact]
    public void AShortfall_GivesNoLinesAndWhatIsAvailable()
    {
        var allocation = FefoAllocator.Allocate([Holding(2, null), Holding(1, new DateOnly(2027, 1, 1))], 4);

        Assert.False(allocation.Sufficient);
        Assert.Empty(allocation.Lines);
        Assert.Equal((4m, 3m), (allocation.Requested, allocation.Available));
        Assert.False(FefoAllocator.Allocate([], 1).Sufficient);
    }

    [Fact]
    public void AnExactQuantity_UsesEveryHoldingNeededAndNoMore()
    {
        var first = Holding(2.5m, new DateOnly(2027, 1, 1));
        var second = Holding(2.5m, new DateOnly(2027, 1, 2));
        var third = Holding(5, new DateOnly(2027, 1, 3));

        var allocation = FefoAllocator.Allocate([third, second, first], 5);

        Assert.Equal([new AllocationLine(first.Id, 2.5m), new AllocationLine(second.Id, 2.5m)], allocation.Lines);
    }

    [Fact]
    public void TheOrder_IsExpiryWithNoneLast_ThenReceivedAt_ThenId()
    {
        var low = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var high = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var jan = new DateOnly(2027, 1, 1);
        var order = FefoAllocator.Order;

        Assert.True(order.Compare(Holding(1, jan), Holding(1, null)) < 0);
        Assert.True(order.Compare(Holding(1, null), Holding(1, jan)) > 0);
        Assert.True(order.Compare(Holding(1, jan), Holding(1, jan.AddDays(1))) < 0);
        Assert.True(order.Compare(Holding(1, null, Received.AddHours(1)), Holding(1, null, Received)) > 0);
        Assert.True(order.Compare(Holding(1, jan, id: low), Holding(1, jan, id: high)) < 0);
        Assert.Equal(0, order.Compare(Holding(1, null, id: low), Holding(1, null, id: low)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AQuantityOfZeroOrLess_IsRefused(decimal requested)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FefoAllocator.Allocate([Holding(1, null)], requested));
        Assert.Throws<ArgumentNullException>(() => FefoAllocator.Allocate(null!, 1));
    }
}
