using Kalgee.Domain.Alerts;
using Kalgee.Domain.StockMasters;

namespace Kalgee.UnitTests.Stock;

[Trait("Batch", "WB-1.4.3")]
public sealed class StockMasterRulesTests
{
    [Theory]
    [Trait("Scenario", "BE-T-162")]
    [InlineData(40, null)]
    [InlineData(30, 30)]
    [InlineData(20, 30)]
    [InlineData(15, 15)]
    [InlineData(7, 7)]
    [InlineData(0, 7)]
    [InlineData(-1, 0)]
    public void ExpiryThreshold_IsTheSmallestNotBelowTheDaysLeft(int daysLeft, int? expected) =>
        Assert.Equal(expected, ExpiryThresholds.Pick(daysLeft, [30, 15, 7]));

    [Fact]
    [Trait("Scenario", "BE-T-115")]
    public void AveragePrice_IsWeightedByQuantity()
    {
        Assert.Equal(57.5m, PriceSummary.Average((10 * 50m) + (30 * 60m), 40));
        Assert.Null(PriceSummary.Average(0, 0));
    }
}
