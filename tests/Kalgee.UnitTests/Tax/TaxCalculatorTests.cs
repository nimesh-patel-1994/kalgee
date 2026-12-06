using System.Globalization;

using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Tax;

/// <summary>The GST of an amount (TS-014 step 4).</summary>
[Trait("Batch", "WB-1.3.2")]
public sealed class TaxCalculatorTests
{
    [Fact]
    [Trait("Scenario", "BE-T-099")]
    public void Calculate_112InclusiveAnd100ExclusiveAt12WithinTheState_GiveTheSameSplit()
    {
        var inclusive = TaxCalculator.Calculate(112m, 12m, inclusive: true, TaxType.Taxable, SupplyType.IntraState);
        var exclusive = TaxCalculator.Calculate(100m, 12m, inclusive: false, TaxType.Taxable, SupplyType.IntraState);

        Assert.Equal(new GstSplit(100.00m, 6.00m, 6.00m, 0m), inclusive);
        Assert.Equal(inclusive, exclusive);
        Assert.Equal((12.00m, 112.00m), (exclusive.Tax, exclusive.Total));
    }

    [Theory]
    [Trait("Scenario", "BE-T-142")]
    [InlineData("0")]
    [InlineData("0.25")]
    [InlineData("3")]
    [InlineData("5")]
    [InlineData("12")]
    [InlineData("18")]
    [InlineData("28")]
    [InlineData("40")]
    public void Calculate_EveryRate_AddsUpToThePaise_AndIgstEqualsCgstPlusSgst(string rate)
    {
        foreach (var amount in new[] { 0m, 0.01m, 0.99m, 1m, 99.99m, 112m, 1234.57m, 999999.99m })
        {
            foreach (var inclusive in new[] { true, false })
            {
                var intra = TaxCalculator.Calculate(amount, Number(rate), inclusive, TaxType.Taxable, SupplyType.IntraState);
                var inter = TaxCalculator.Calculate(amount, Number(rate), inclusive, TaxType.Taxable, SupplyType.InterState);

                Assert.Equal(amount, inclusive ? intra.Total : intra.TaxableValue);
                Assert.Equal(intra.TaxableValue, inter.TaxableValue);
                Assert.Equal(intra.Cgst + intra.Sgst, inter.Igst);
                Assert.Equal((0m, 0m, 0m), (inter.Cgst, inter.Sgst, intra.Igst));
                Assert.InRange(intra.Cgst - intra.Sgst, -0.01m, 0.01m);
                Assert.All(new[] { intra.TaxableValue, intra.Cgst, intra.Sgst, inter.Igst }, v => Assert.Equal(decimal.Round(v, 2), v));
            }
        }
    }

    [Theory]
    [Trait("Scenario", "BE-T-142")]
    // Half a paisa goes away from zero: 5 % of 0.10 is 0.005.
    [InlineData("0.10", "5", false, "0.10", "0.01", "0.00")]
    // An odd paisa of tax goes to CGST.
    [InlineData("100.20", "5", false, "100.20", "2.51", "2.50")]
    [InlineData("100.00", "18", true, "84.75", "7.63", "7.62")]
    [InlineData("1.00", "3", true, "0.97", "0.02", "0.01")]
    public void Calculate_RoundsToThePaisa(string amount, string rate, bool inclusive, string taxable, string cgst, string sgst)
    {
        var split = TaxCalculator.Calculate(Number(amount), Number(rate), inclusive, TaxType.Taxable, SupplyType.IntraState);

        Assert.Equal(new GstSplit(Number(taxable), Number(cgst), Number(sgst), 0m), split);
    }

    [Theory]
    [Trait("Scenario", "BE-T-142")]
    [InlineData(TaxType.NilRated)]
    [InlineData(TaxType.Exempt)]
    [InlineData(TaxType.ZeroRated)]
    public void Calculate_SupplyWithoutTax_HasNoTaxLines_AndTheAmountIsTheTaxableValue(TaxType taxType)
    {
        foreach (var inclusive in new[] { true, false })
        {
            foreach (var supply in new[] { SupplyType.IntraState, SupplyType.InterState })
            {
                Assert.Equal(new GstSplit(112m, 0m, 0m, 0m), TaxCalculator.Calculate(112m, 12m, inclusive, taxType, supply));
            }
        }
    }

    private static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
