using Kalgee.Domain.Stock;

namespace Kalgee.UnitTests.Stock;

/// <summary>The only writer of stock quantities and the limits of quantities, costs and numbers (TS-017 MS-1.4 steps 2 and 3, SD-106).</summary>
[Trait("Batch", "WB-1.4.2")]
[Trait("Scenario", "BE-T-159")]
public sealed class StockPostingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 30, 0, TimeSpan.Zero);

    private static StockItem Item(HoldingKind kind = HoldingKind.Batch) =>
        new() { ItemType = kind == HoldingKind.Batch ? StockItemType.FinishedGood : StockItemType.RawMaterial, RefId = Guid.NewGuid(), HoldingKind = kind };

    private static StockPosting Posting(MovementSource source = MovementSource.Opening) => new(source, Now, Guid.NewGuid(), "Count", "stock-adjustment", Guid.NewGuid());

    [Fact]
    public void AReceive_SetsTheHolding_TheItemAndTheLot_AndWritesTheMovement()
    {
        var item = Item(HoldingKind.Lot);
        var lot = new InventoryLot { Number = "L-1", StockItemId = item.Id, UnitCost = 12.5m };

        var movement = Posting().Receive(item, lot, 50);

        Assert.Equal((50m, 50m, 50m), (lot.QtyOnHand, lot.QtyReceived, item.OnHandQty));
        Assert.Equal((lot.Id, (Guid?)null, 50m, 50m, 12.5m), (movement.InventoryLotId!.Value, movement.StockBatchId, movement.QtyDelta, movement.BalanceAfter, movement.UnitCost!.Value));
        Assert.Equal((MovementSource.Opening, Now, "Count"), (movement.Source, movement.OccurredAt, movement.Reason));
        Assert.Equal(lot.Id, movement.HoldingId);
    }

    [Fact]
    public void IncreaseAndDecrease_KeepTheItemTheSumOfItsHoldings()
    {
        var item = Item();
        var first = new StockBatch { Number = "B-1", StockItemId = item.Id };
        var second = new StockBatch { Number = "B-2", StockItemId = item.Id };
        var posting = Posting(MovementSource.Adjustment);
        posting.Receive(item, first, 3);
        posting.Receive(item, second, 4);

        var up = posting.Increase(item, first, 2);
        var down = posting.Decrease(item, second, 4);

        Assert.Equal((5m, 0m, 5m), (first.QtyOnHand, second.QtyOnHand, item.OnHandQty));
        Assert.Equal((2m, 9m), (up.QtyDelta, up.BalanceAfter));
        Assert.Equal((-4m, 5m, second.Id), (down.QtyDelta, down.BalanceAfter, down.StockBatchId!.Value));
    }

    [Fact]
    public void AHoldingNeverGoesBelowZero_AndAMovementIsNeverZeroOrOfAnotherItem()
    {
        var item = Item();
        var batch = new StockBatch { Number = "B-1", StockItemId = item.Id };
        var posting = Posting();
        posting.Receive(item, batch, 3);

        Assert.Throws<InvalidOperationException>(() => posting.Decrease(item, batch, 4));
        Assert.Throws<InvalidOperationException>(() => posting.Receive(item, batch, 1));
        Assert.Throws<InvalidOperationException>(() => posting.Increase(item, batch, 0));
        Assert.Throws<InvalidOperationException>(() => posting.Increase(Item(), batch, 1));
        Assert.Equal((3m, 3m), (batch.QtyOnHand, item.OnHandQty));
    }

    [Theory]
    [InlineData(1.5, 0, false)]
    [InlineData(2, 0, true)]
    [InlineData(0.125, 3, true)]
    [InlineData(0.1255, 3, false)]
    [InlineData(0, 2, false)]
    [InlineData(-1, 2, false)]
    [InlineData(9999999.999, 3, true)]
    [InlineData(10000000, 0, false)]
    public void AQuantity_IsAboveZero_WithinTheMaximum_AndHasAtMostTheUnitsDecimals(decimal quantity, int decimals, bool valid) =>
        Assert.Equal(valid, StockRules.IsValidQuantity(quantity, decimals));

    [Theory]
    [InlineData(0, true)]
    [InlineData(12.3456, true)]
    [InlineData(12.34567, false)]
    [InlineData(-0.01, false)]
    public void AUnitCost_IsZeroOrMore_WithAtMostFourDecimals(decimal cost, bool valid) => Assert.Equal(valid, StockRules.IsValidUnitCost(cost));

    [Theory]
    [InlineData("B-261207-1", true)]
    [InlineData("lot_7/a.b", true)]
    [InlineData("LOT/7.A", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("with space", false)]
    [InlineData("1234567890123456789012345678901", false)]
    public void AHoldingNumber_IsShortAndPlain(string? number, bool valid) => Assert.Equal(valid, StockRules.IsValidHoldingNumber(number));

    [Fact]
    public void ANumberLeftEmpty_IsGivenByKindAndCompanyDate()
    {
        Assert.Equal("B-261207-", StockRules.AutoNumberPrefix(HoldingKind.Batch, new DateOnly(2026, 12, 7)));
        Assert.Equal("L-270101-", StockRules.AutoNumberPrefix(HoldingKind.Lot, new DateOnly(2027, 1, 1)));
    }
}
