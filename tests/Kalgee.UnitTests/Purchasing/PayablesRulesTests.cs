using Kalgee.Domain.Purchasing;

namespace Kalgee.UnitTests.Purchasing;

/// <summary>What a supplier is owed and how old it is (TS-028 steps 4 and 6). Pure rules, no database.</summary>
[Trait("Scenario", "BE-T-186")]
[Trait("Batch", "WB-2.1.4")]
public sealed class PayablesRulesTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 20);

    [Fact]
    public void ABillOf10000PaidWith4000_Owes6000()
    {
        Assert.Equal(6000m, SupplierBalance.BillOutstanding(10000, 4000, 0));
        Assert.Equal(0m, SupplierBalance.BillExcess(10000, 4000, 0));
        Assert.Equal(6000m, SupplierBalance.Payable(10000, 4000, 0));
    }

    [Fact]
    public void ADebitNoteOnAPaidBill_IsCreditAndNotANegativeBill()
    {
        Assert.Equal(0m, SupplierBalance.BillOutstanding(5000, 5000, 2000));
        Assert.Equal(2000m, SupplierBalance.BillExcess(5000, 5000, 2000));
        Assert.Equal(-2000m, SupplierBalance.Payable(5000, 5000, 2000));
        // A debit note that only reduces the bill is no credit.
        Assert.Equal((3000m, 0m), (SupplierBalance.BillOutstanding(5000, 0, 2000), SupplierBalance.BillExcess(5000, 0, 2000)));
    }

    [Fact]
    public void BillsDue5DaysAhead_AndPast10_45_75_And120Days_FallInTheirOwnBucket()
    {
        var bills = new[] { -5, 10, 45, 75, 120 }.Select((late, i) => (AsOf.AddDays(-late), (i + 1) * 100m));

        var ageing = PayableAgeing.Build(bills, AsOf, unallocatedCredit: 1000);

        Assert.Equal((100m, 200m, 300m, 400m, 500m), (ageing.NotDue, ageing.Days1To30, ageing.Days31To60, ageing.Days61To90, ageing.Over90));
        Assert.Equal((1500m, 1000m, 500m), (ageing.Buckets, ageing.UnallocatedCredit, ageing.Net));
    }

    [Theory]
    [InlineData(-30, AgeBucket.NotDue)]
    [InlineData(0, AgeBucket.NotDue)]
    [InlineData(1, AgeBucket.Days1To30)]
    [InlineData(30, AgeBucket.Days1To30)]
    [InlineData(31, AgeBucket.Days31To60)]
    [InlineData(60, AgeBucket.Days31To60)]
    [InlineData(61, AgeBucket.Days61To90)]
    [InlineData(90, AgeBucket.Days61To90)]
    [InlineData(91, AgeBucket.Over90)]
    public void TheBucketsChangeAtTheirBoundaries(int daysPastDue, AgeBucket expected) =>
        Assert.Equal(expected, PayableAgeing.BucketOf(AsOf.AddDays(-daysPastDue), AsOf));

    [Fact]
    public void Ageings_AddUp_AndNoBillsMeansOnlyTheCredit()
    {
        var one = PayableAgeing.Build([(AsOf.AddDays(-5), 100m)], AsOf, 0);
        var two = PayableAgeing.Build([], AsOf, 250);

        var sum = one.Plus(two);

        Assert.Equal((0m, 100m, 250m, -150m), (sum.NotDue, sum.Days1To30, sum.UnallocatedCredit, sum.Net));
        Assert.Equal(PayableAgeing.Empty, PayableAgeing.Build([], AsOf, 0));
    }

    [Theory]
    [InlineData(0, "Rupees Zero Only")]
    [InlineData(118, "Rupees One Hundred Eighteen Only")]
    [InlineData(1238.4, "Rupees One Thousand Two Hundred Thirty Eight and Forty Paise Only")]
    [InlineData(100000, "Rupees One Lakh Only")]
    [InlineData(12345678.05, "Rupees One Crore Twenty Three Lakh Forty Five Thousand Six Hundred Seventy Eight and Five Paise Only")]
    public void TheAmountIsWrittenInIndianGrouping(double amount, string words) => Assert.Equal(words, AmountInWords.Rupees((decimal)amount));
}
