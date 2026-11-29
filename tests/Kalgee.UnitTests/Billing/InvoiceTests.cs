using Kalgee.Domain.Billing;

namespace Kalgee.UnitTests.Billing;

/// <summary>Invoice numbers and the GST split (TS-010 steps 2 and 3). All values are dummy data.</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class InvoiceTests
{
    [Fact]
    [Trait("Scenario", "BE-T-082")]
    public void Numbers_AreConsecutiveWithinOneFinancialYear()
    {
        var year = InvoiceNumber.FinancialYear(new DateOnly(2026, 11, 15));

        Assert.Equal(
            ["KLG/2627/00001", "KLG/2627/00002", "KLG/2627/00003"],
            Enumerable.Range(1, 3).Select(n => InvoiceNumber.Format("KLG", year, n)));
    }

    [Theory]
    [Trait("Scenario", "BE-T-082")]
    [InlineData("2026-04-01", "2627")]
    [InlineData("2027-03-31", "2627")]
    [InlineData("2027-04-01", "2728")]
    [InlineData("2099-12-31", "9900")]
    public void FinancialYear_StartsInApril(string date, string expected) =>
        Assert.Equal(expected, InvoiceNumber.FinancialYear(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    [Trait("Scenario", "BE-T-082")]
    public void NumberLongerThan16Characters_IsRefused()
    {
        Assert.Equal("ABCDE/2627/99999", InvoiceNumber.Format("ABCDE", "2627", 99_999));
        Assert.Throws<InvalidOperationException>(() => InvoiceNumber.Format("ABCDE", "2627", 100_000));
        Assert.Throws<InvalidOperationException>(() => InvoiceNumber.Format("ABCDEF", "2627", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceNumber.Format("KLG", "2627", 0));
    }

    [Theory]
    [Trait("Scenario", "BE-T-129")]
    [InlineData("999.50", "18", true, "89.96", "89.96", "0")]
    [InlineData("999.50", "18", false, "0", "0", "179.91")]
    [InlineData("0.25", "10", false, "0", "0", "0.03")]
    [InlineData("100", "0", true, "0", "0", "0")]
    public void Tax_IsSplitByStateAndEachPartRoundedHalfUp(string value, string rate, bool sameState, string cgst, string sgst, string igst)
    {
        static decimal Number(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(new TaxSplit(Number(cgst), Number(sgst), Number(igst)), TaxSplit.For(Number(value), Number(rate), sameState));
    }
}
