using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Subscriptions;

/// <summary>The subscription state machine and the billing periods (TS-008 steps 2 to 5 and 7).</summary>
[Trait("Batch", "WB-1.2.1")]
public sealed class SubscriptionTests
{
    private const int TrialDays = 14;
    private const int GraceDays = 3;

    private static readonly DateOnly Start = new(2026, 3, 10);
    private static readonly PlanTerms Small = new(499m, GraceDays, 5, 100, 200, null, false, ["products"]);
    private static readonly PlanTerms Large = new(1999m, 10, 50, null, null, 1200, true, ["products", "stock"]);

    [Fact]
    [Trait("Scenario", "BE-T-077")]
    public void Upgrade_MidCycle_AppliesTheNewTermsAtOnceAndKeepsTheDates()
    {
        var subscription = In(SubscriptionStatus.Active);
        var dates = (subscription.StartDate, subscription.EndDate);
        var plan = Guid.NewGuid();

        subscription.ChangePlan(SubscriptionAction.Upgrade, plan, BillingCycle.Yearly, Large);

        Assert.Equal((plan, BillingCycle.Yearly, SubscriptionStatus.Active), (subscription.PlanId, subscription.Cycle, subscription.Status));
        Assert.Equal((1999m, 10, true), (subscription.Price, subscription.GraceDays, subscription.Ecommerce));
        Assert.Equal((50, (int?)null, (int?)null, 1200), (subscription.MaxStaff, subscription.MaxProducts, subscription.MaxOrdersPerMonth, subscription.ApiRequestsPerMinute));
        Assert.Equal(["products", "stock"], subscription.Modules);
        Assert.Equal(dates, (subscription.StartDate, subscription.EndDate));
    }

    [Theory]
    [Trait("Scenario", "BE-T-125")]
    [InlineData(SubscriptionStatus.Trial, "Upgrade,Downgrade,Renew,Cancel")]
    [InlineData(SubscriptionStatus.Active, "Upgrade,Downgrade,Renew,Pause,Cancel")]
    [InlineData(SubscriptionStatus.Grace, "Upgrade,Downgrade,Renew,Cancel")]
    [InlineData(SubscriptionStatus.Paused, "Upgrade,Downgrade,Resume")]
    [InlineData(SubscriptionStatus.Expired, "Assign,Renew")]
    [InlineData(SubscriptionStatus.Cancelled, "Assign,Renew")]
    public void EveryAction_FromEveryStatus_IsAllowedOrRefused(SubscriptionStatus status, string allowed)
    {
        var expected = allowed.Split(',').Select(Enum.Parse<SubscriptionAction>).ToHashSet();
        foreach (var action in Enum.GetValues<SubscriptionAction>())
        {
            var subscription = In(status);
            Assert.True(expected.Contains(action) == subscription.Allows(action), $"{action} from {status}");
            if (action == SubscriptionAction.Assign)
            {
                continue;
            }

            if (expected.Contains(action))
            {
                Apply(subscription, action);
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => Apply(subscription, action));
                Assert.Equal(status, subscription.Status);
            }
        }
    }

    [Theory]
    [Trait("Scenario", "BE-T-125")]
    [InlineData("2026-03-10", BillingCycle.Weekly, "2026-03-16")]
    [InlineData("2026-12-28", BillingCycle.Weekly, "2027-01-03")]
    [InlineData("2026-03-10", BillingCycle.Monthly, "2026-04-09")]
    [InlineData("2026-03-01", BillingCycle.Monthly, "2026-03-31")]
    [InlineData("2026-01-31", BillingCycle.Monthly, "2026-02-27")]
    [InlineData("2028-01-31", BillingCycle.Monthly, "2028-02-28")]
    [InlineData("2026-02-28", BillingCycle.Monthly, "2026-03-30")]
    [InlineData("2028-02-29", BillingCycle.Monthly, "2028-03-30")]
    [InlineData("2028-02-28", BillingCycle.Monthly, "2028-03-27")]
    [InlineData("2026-04-30", BillingCycle.Monthly, "2026-05-30")]
    [InlineData("2026-03-10", BillingCycle.Yearly, "2027-03-09")]
    [InlineData("2028-02-29", BillingCycle.Yearly, "2029-02-27")]
    [InlineData("2027-02-28", BillingCycle.Yearly, "2028-02-28")]
    [InlineData("2027-03-01", BillingCycle.Yearly, "2028-02-29")]
    public void BillingPeriod_EndsOnTheLastDayOfTheCycle(string start, BillingCycle cycle, string end) =>
        Assert.Equal(Date(end), BillingPeriod.End(Date(start), cycle));

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Renewals_FromAMonthEnd_StayAtTheMonthEnd()
    {
        var subscription = Subscription.Assign(Guid.NewGuid(), Guid.NewGuid(), BillingCycle.Monthly, 0, Small, Date("2026-01-31"));
        List<DateOnly> ends = [subscription.EndDate];
        for (var i = 0; i < 3; i++)
        {
            subscription.Renew(null, Date("2026-02-01"));
            ends.Add(subscription.EndDate);
        }

        Assert.Equal([Date("2026-02-27"), Date("2026-03-30"), Date("2026-04-29"), Date("2026-05-30")], ends);
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Assign_WithTrialDays_IsATrialThatEndsWithThem()
    {
        var trial = In(SubscriptionStatus.Trial);
        var paid = In(SubscriptionStatus.Active);

        Assert.Equal((Start, Start.AddDays(TrialDays - 1)), (trial.StartDate, trial.EndDate));
        Assert.Equal((Start, Date("2026-04-09")), (paid.StartDate, paid.EndDate));

        trial.Renew(null, Start);

        Assert.Equal((SubscriptionStatus.Active, BillingPeriod.End(Start.AddDays(TrialDays), BillingCycle.Monthly)), (trial.Status, trial.EndDate));
    }

    [Theory]
    [Trait("Scenario", "BE-T-125")]
    [InlineData(0, SubscriptionStatus.Active, false)]
    [InlineData(1, SubscriptionStatus.Grace, true)]
    [InlineData(GraceDays, SubscriptionStatus.Grace, true)]
    [InlineData(GraceDays + 1, SubscriptionStatus.Expired, true)]
    [InlineData(60, SubscriptionStatus.Expired, true)]
    public void Advance_FollowsTheEndDateAndTheGraceDays(int daysAfterEnd, SubscriptionStatus expected, bool changes)
    {
        var subscription = In(SubscriptionStatus.Active);
        var today = subscription.EndDate.AddDays(daysAfterEnd);

        Assert.Equal(changes, subscription.Advance(today));
        Assert.Equal(expected, subscription.Status);
        Assert.False(subscription.Advance(today));
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Advance_WithoutGraceDays_ExpiresTheDayAfterTheEnd()
    {
        var subscription = Subscription.Assign(Guid.NewGuid(), Guid.NewGuid(), BillingCycle.Weekly, 0, Small with { GraceDays = 0 }, Start);

        subscription.Advance(subscription.EndDate.AddDays(1));

        Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Actions_AreJudgedAsOfTheDay_WhenTheStatusIsBehind()
    {
        // Monthly from Start.
        var subscription = In(SubscriptionStatus.Active);
        var end = subscription.EndDate;

        Assert.True(subscription.Allows(SubscriptionAction.Pause, end));
        Assert.False(subscription.Allows(SubscriptionAction.Pause, end.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => subscription.Pause(end.AddDays(1)));
        foreach (var action in new[] { SubscriptionAction.Upgrade, SubscriptionAction.Downgrade, SubscriptionAction.Cancel })
        {
            Assert.True(subscription.Allows(action, end.AddDays(GraceDays)), $"{action} in grace");
            Assert.False(subscription.Allows(action, end.AddDays(GraceDays + 1)), $"{action} after grace");
        }

        Assert.True(subscription.Allows(SubscriptionAction.Renew, end.AddDays(GraceDays + 1)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void PauseAndResume_MoveTheEndDateByThePausedDays()
    {
        var subscription = In(SubscriptionStatus.Active);
        var end = subscription.EndDate;

        subscription.Pause(Start.AddDays(5));
        Assert.False(subscription.Advance(end.AddDays(100)));
        subscription.Resume(Start.AddDays(45));

        Assert.Equal((SubscriptionStatus.Active, end.AddDays(40), (DateOnly?)null), (subscription.Status, subscription.EndDate, subscription.PausedOn));
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Cancel_EndsAtTheEndDateWithoutGrace_AndRenewUndoesIt()
    {
        var subscription = In(SubscriptionStatus.Active);
        var end = subscription.EndDate;

        subscription.Cancel(Start);
        Assert.Equal((SubscriptionStatus.Active, true), (subscription.Status, subscription.CancelAtEnd));
        Assert.False(subscription.Allows(SubscriptionAction.Cancel));
        Assert.True(subscription.Advance(end.AddDays(1)));
        Assert.Equal(SubscriptionStatus.Cancelled, subscription.Status);

        subscription.Renew(null, end.AddDays(1));

        Assert.Equal((SubscriptionStatus.Active, false), (subscription.Status, subscription.CancelAtEnd));
        Assert.Equal(BillingPeriod.End(end.AddDays(1), BillingCycle.Monthly), subscription.EndDate);
    }

    [Fact]
    [Trait("Scenario", "BE-T-125")]
    public void Cancel_DuringGrace_EndsAtOnce()
    {
        var subscription = In(SubscriptionStatus.Grace);

        subscription.Cancel(subscription.EndDate.AddDays(1));

        Assert.Equal(SubscriptionStatus.Cancelled, subscription.Status);
    }

    [Theory]
    [Trait("Scenario", "BE-T-125")]
    [InlineData(1, SubscriptionStatus.Active)]
    [InlineData(32, SubscriptionStatus.Grace)]
    [InlineData(90, SubscriptionStatus.Expired)]
    public void Renew_LongAfterTheEnd_ExtendsFromTheOldEnd(int daysAfterEnd, SubscriptionStatus expected)
    {
        var subscription = In(SubscriptionStatus.Expired);
        var end = subscription.EndDate;

        subscription.Renew(Large, end.AddDays(daysAfterEnd));

        Assert.Equal(BillingPeriod.End(end.AddDays(1), BillingCycle.Monthly), subscription.EndDate);
        Assert.Equal((1999m, 10), (subscription.Price, subscription.GraceDays));
        Assert.Equal(daysAfterEnd == 32 ? SubscriptionStatus.Grace : expected, subscription.Status);
    }

    [Theory]
    [Trait("Scenario", "BE-T-126")]
    [InlineData(CompanyStatus.Suspended, StatusChangeSource.Subscription, true)]
    [InlineData(CompanyStatus.Suspended, StatusChangeSource.Manual, false)]
    [InlineData(CompanyStatus.Suspended, StatusChangeSource.Offboarding, false)]
    [InlineData(CompanyStatus.Expired, null, true)]
    public void Company_OnlyASuspensionOfTheSubscriptionIsLifted(CompanyStatus status, StatusChangeSource? source, bool follows)
    {
        var company = new Company(
            new CompanyProfile("Sample", "1 Sample Road", null, "Sample City", "380001", "office@example.test", "+919800000000"),
            Gstin.Parse("24AAAAA0000A1Z8", out _)!,
            status);

        Assert.Equal(follows, company.TryFollowSubscription(CompanyStatus.Active, source));
        Assert.Equal(follows ? CompanyStatus.Active : status, company.Status);
    }

    /// <summary>A monthly subscription brought into the status through the domain's own methods.</summary>
    private static Subscription In(SubscriptionStatus status)
    {
        var subscription = Subscription.Assign(
            Guid.NewGuid(), Guid.NewGuid(), BillingCycle.Monthly, status == SubscriptionStatus.Trial ? TrialDays : 0, Small, Start);
        switch (status)
        {
            case SubscriptionStatus.Grace:
                subscription.Advance(subscription.EndDate.AddDays(1));
                break;
            case SubscriptionStatus.Expired:
                subscription.Advance(subscription.EndDate.AddDays(GraceDays + 1));
                break;
            case SubscriptionStatus.Paused:
                subscription.Pause(Start);
                break;
            case SubscriptionStatus.Cancelled:
                subscription.Cancel(Start);
                subscription.Advance(subscription.EndDate.AddDays(1));
                break;
        }

        Assert.Equal(status, subscription.Status);
        return subscription;
    }

    private static void Apply(Subscription subscription, SubscriptionAction action)
    {
        switch (action)
        {
            case SubscriptionAction.Upgrade or SubscriptionAction.Downgrade:
                subscription.ChangePlan(action, Guid.NewGuid(), BillingCycle.Monthly, Large);
                break;
            case SubscriptionAction.Renew:
                subscription.Renew(null, Start);
                break;
            case SubscriptionAction.Pause:
                subscription.Pause(Start);
                break;
            case SubscriptionAction.Resume:
                subscription.Resume(Start);
                break;
            case SubscriptionAction.Cancel:
                subscription.Cancel(Start);
                break;
        }
    }

    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
