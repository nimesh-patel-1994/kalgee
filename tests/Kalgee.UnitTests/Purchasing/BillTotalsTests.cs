using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Purchasing;

/// <summary>Input tax, rounding and totals of a purchase bill, and the cost it settles (TS-027 steps 1 and 4).</summary>
[Trait("Scenario", "BE-T-179")]
[Trait("Batch", "WB-2.1.3")]
public sealed class BillTotalsTests
{
    [Fact]
    public void TaxIsSplitByTheSupply()
    {
        var intra = BillTotals.Calculate([new DocumentLineInput(2, 50, 5)], (0, 0), (0, 0), 0, SupplyType.IntraState);
        Assert.Equal((2.5m, 2.5m, 0m, 105m), (intra.Cgst, intra.Sgst, intra.Igst, intra.GrandTotal));

        var inter = BillTotals.Calculate([new DocumentLineInput(2, 50, 18)], (0, 0), (0, 0), 0, SupplyType.InterState);
        Assert.Equal((0m, 0m, 18m, 118m), (inter.Cgst, inter.Sgst, inter.Igst, inter.GrandTotal));
    }

    [Theory]
    [InlineData("33.33", "89.99")]
    // quantity x rate - discount = 89.9999, rounded to paise.
    [InlineData("33.3333", "90.00")]
    public void ALineIsRoundedToPaise_AfterItsDiscount(string rate, string taxable)
    {
        var sums = BillTotals.Calculate(
            [new DocumentLineInput(3, Number(rate), 0, 10)], (0, 0), (0, 0), 0, SupplyType.IntraState);

        Assert.Equal(Number(taxable), sums.Subtotal);
    }

    [Fact]
    public void FreightAndChargesAreTaxed_AndTheTotalsAddUpToThePaisa()
    {
        var sums = BillTotals.Calculate(
            [new DocumentLineInput(3, 33.33m, 5, 10), new DocumentLineInput(1, 10.10m, 18)], (100, 18), (25, 0), 0.40m, SupplyType.IntraState);

        Assert.Equal(100.09m, sums.Subtotal);
        Assert.Equal((100m, 9m, 9m), (sums.Freight.Amounts.TaxableValue, sums.Freight.Amounts.Cgst, sums.Freight.Amounts.Sgst));
        Assert.Equal((25m, 0m), (sums.OtherCharges.Amounts.TaxableValue, sums.OtherCharges.Amounts.Tax));
        Assert.Equal(sums.Lines.Sum(l => l.Amounts.Cgst) + 9m, sums.Cgst);
        Assert.Equal(sums.Lines.Sum(l => l.Amounts.Sgst) + 9m, sums.Sgst);
        Assert.Equal(sums.Subtotal + 100m + 25m + sums.Cgst + sums.Sgst + sums.Igst + 0.40m, sums.GrandTotal);
    }

    [Fact]
    public void TheLotCost_WeighsTheBilledRateAgainstTheOrderRate()
    {
        Assert.Equal(55m, BillCostRule.LotCost(100, 50, [(100, 55)]));
        Assert.Equal(55m, BillCostRule.LotCost(40, 50, [(20, 60)]));
        // Every bill of the received line counts, and all of it billed gives the billed rates alone.
        Assert.Equal(65m, BillCostRule.LotCost(40, 50, [(20, 60), (20, 70)]));
        Assert.Equal(33.3333m, BillCostRule.NetRate(100, 3));
    }

    private static decimal Number(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
