using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Purchasing;

[Trait("Scenario", "BE-T-167")]
[Trait("Batch", "WB-2.1.1")]
public sealed class DocumentTotalsTests
{
    [Fact]
    public void WithinTheState_TheRateIsHalfCgstAndHalfSgst()
    {
        var line = Assert.Single(DocumentTotals.Calculate([new(3, 33.3333m, 18)], SupplyType.IntraState).Lines);

        Assert.Equal((0m, 9m, 9m), (line.IgstRate, line.CgstRate, line.SgstRate));
        Assert.Equal(new GstSplit(100.00m, 9.00m, 9.00m, 0), line.Amounts);
    }

    [Fact]
    public void BetweenStates_TheRateIsIgst()
    {
        var sums = DocumentTotals.Calculate([new(3, 33.3333m, 18)], SupplyType.InterState);

        var line = Assert.Single(sums.Lines);
        Assert.Equal((18m, 0m, 0m), (line.IgstRate, line.CgstRate, line.SgstRate));
        Assert.Equal(new GstSplit(100.00m, 0, 0, 18.00m), line.Amounts);
        Assert.Equal((100.00m, 18.00m, 118.00m), (sums.Subtotal, sums.TaxTotal, sums.GrandTotal));
    }

    [Fact]
    public void AZeroRateLine_HasNoTax()
    {
        var sums = DocumentTotals.Calculate([new(2, 50, 0)], SupplyType.IntraState);

        Assert.Equal((100m, 0m, 100m), (sums.Subtotal, sums.TaxTotal, sums.GrandTotal));
    }

    [Fact]
    public void TotalsAreTheSumsOfTheRoundedLines()
    {
        // 0.335 rounds to 0.34 on every line; rounding the sum instead would give 33.50.
        var sums = DocumentTotals.Calculate([.. Enumerable.Repeat(new DocumentLineInput(1, 0.335m, 5), 100)], SupplyType.IntraState);

        Assert.Equal(34.00m, sums.Subtotal);
        Assert.Equal(sums.Lines.Sum(l => l.Amounts.Tax), sums.TaxTotal);
        Assert.Equal(sums.Lines.Sum(l => l.Amounts.Total), sums.GrandTotal);
    }
}
