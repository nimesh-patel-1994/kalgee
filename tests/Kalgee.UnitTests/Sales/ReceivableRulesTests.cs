using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;

namespace Kalgee.UnitTests.Sales;

/// <summary>What a customer owes, the receivable ageing, the device time of the offline sync (TS-032). Pure, no database.</summary>
[Trait("Scenario", "BE-T-210")]
[Trait("Batch", "WB-2.2.3")]
public sealed class ReceivableRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Fact]
    public void AnInvoicePartPaid_OwesTheRest()
    {
        Assert.Equal(3000m, CustomerBalance.InvoiceOutstanding(5000, 2000, 0));
        Assert.Equal(0m, CustomerBalance.InvoiceExcess(5000, 2000, 0));
    }

    [Fact]
    public void ACreditNoteOnAPaidInvoice_IsCustomerCredit_NotANegativeInvoice()
    {
        Assert.Equal(0m, CustomerBalance.InvoiceOutstanding(5000, 5000, 1000));
        Assert.Equal(1000m, CustomerBalance.InvoiceExcess(5000, 5000, 1000));
        Assert.Equal(0m, CustomerBalance.InvoiceOutstanding(5000, 4000, 1000));
    }

    [Fact]
    public void TheCustomerBalance_IsInvoicesLessReceiptsAndCreditNotes()
    {
        Assert.Equal(3000m, CustomerBalance.Receivable(5000, 2000, 0));
        Assert.Equal(-1000m, CustomerBalance.Receivable(0, 1000, 0));
        Assert.Equal(2000m, CustomerBalance.Receivable(5000, 2000, 1000));
    }

    [Fact]
    public void Ageing_PutsEachInvoiceInTheBucketOfItsDaysPastDue_AndNetsTheAdvance()
    {
        var amounts = ReceivableAgeing.Build(
            [(Today.AddDays(-10), 2000m), (Today.AddDays(-45), 1000m), (Today.AddDays(30), 3000m)],
            Today,
            1000m);

        Assert.Equal((3000m, 2000m, 1000m, 0m, 0m), (amounts.NotDue, amounts.Days1To30, amounts.Days31To60, amounts.Days61To90, amounts.Over90));
        Assert.Equal((6000m, 1000m, 5000m), (amounts.Buckets, amounts.UnallocatedCredit, amounts.Net));
    }

    [Theory]
    [InlineData(0, AgeBucket.NotDue)]
    [InlineData(-5, AgeBucket.NotDue)]
    [InlineData(1, AgeBucket.Days1To30)]
    [InlineData(30, AgeBucket.Days1To30)]
    [InlineData(31, AgeBucket.Days31To60)]
    [InlineData(60, AgeBucket.Days31To60)]
    [InlineData(61, AgeBucket.Days61To90)]
    [InlineData(90, AgeBucket.Days61To90)]
    [InlineData(91, AgeBucket.Over90)]
    public void TheBucketEdges_AreWholeDaysPastTheDueDate(int daysLate, AgeBucket expected) =>
        Assert.Equal(expected, PayableAgeing.BucketOf(Today.AddDays(-daysLate), Today));

    [Fact]
    public void Ageing_OfNothing_IsEmpty() => Assert.Equal(ReceivableAgeing.Empty, ReceivableAgeing.Build([], Today, 0));

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(0, true)]
    [InlineData(-60 * 24 * 7, true)]
    [InlineData((-60 * 24 * 7) - 1, false)]
    public void TheDeviceTime_IsAcceptedFiveMinutesAheadAndSevenDaysBack(int minutesFromServer, bool accepted)
    {
        var server = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

        Assert.Equal(accepted, DeviceTimeRule.IsAcceptable(server.AddMinutes(minutesFromServer), server));
    }

    [Theory]
    [InlineData("insufficient-stock", SyncOutcome.Conflict)]
    [InlineData("batch-expired", SyncOutcome.Conflict)]
    [InlineData("price-above-mrp", SyncOutcome.Conflict)]
    [InlineData("customer-required", SyncOutcome.Rejected)]
    [InlineData("b2b-needs-gstin", SyncOutcome.Rejected)]
    [InlineData("product-not-sellable", SyncOutcome.Rejected)]
    public void OnlyAChangedStockOrBatchOrPrice_IsAConflict(string code, SyncOutcome expected) =>
        Assert.Equal(expected, SyncRules.OutcomeOfRefusal(code));
}
