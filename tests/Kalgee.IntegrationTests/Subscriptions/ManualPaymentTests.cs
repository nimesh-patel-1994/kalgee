using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Manual payments, renewal on payment and the payment history (TS-010 steps 6 and 7, REQ-011).</summary>
[Trait("Batch", "WB-1.2.2")]
public sealed class ManualPaymentTests : BillingTestBase
{
    /// <summary>The subscription assigned on the test day ends on 2026-12-14; this is the next period.</summary>
    private const string NextDay = "2026-12-15";

    private static readonly DateOnly NextEnd = new(2027, 1, 14);

    public ManualPaymentTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-130")]
    public async Task Payment_PaysTheInvoice_ExtendsTheSubscription_NotifiesAndShowsInTheHistory()
    {
        var (platform, invoice) = await UnpaidAsync();

        var payment = await ExpectAsync(PayAsync(platform, invoice, 1180m), HttpStatusCode.Created);

        Assert.Equal(
            ("manual", "paid", "bank-transfer", "TEST-REF-1", Text(invoice, "number"), 1180m),
            (Text(payment, "channel"), Text(payment, "status"), Text(payment, "method"), Text(payment, "reference"), Text(payment, "invoiceNumber"), Money(payment, "amount")));
        Assert.StartsWith("2026-11-15T00:00:00", Text(payment, "paidAt"), StringComparison.Ordinal);
        var paid = await ExpectAsync(platform.GetAsync($"{Invoices}/{Id(invoice)}"), HttpStatusCode.OK);
        Assert.Equal(("paid", Text(payment, "paidAt")), (Text(paid, "status"), Text(paid, "paidAt")));
        var subscription = await SubscriptionAsync(CompanyA);
        Assert.Equal((NextEnd, SubscriptionStatus.Active), (subscription.EndDate, subscription.Status));
        Assert.Equal("payment", (await EventRowsAsync(CompanyA))[^1].Action);
        var history = await HistoryAsync(platform, CompanyA);
        Assert.Equal(Id(payment), Id(Assert.Single(history)));
        Assert.Empty(await HistoryAsync(platform, CompanyB));
        Assert.Equal(NotificationType.PaymentReceived, Assert.Single(await NotificationsAsync(CompanyA)).Type);
        Assert.Single(Factory.Emails.Sent, m => m.Template == EmailTemplate.Notification && m.To == EmailA
            && m.Text == $"We received INR 1180.00 for invoice {Text(invoice, "number")}.");
        await ExpectProblemAsync(PayAsync(platform, invoice, 1180m), 422, "invoice-not-payable");
        await ExpectProblemAsync(platform.GetAsync($"/v1/platform/companies/{Guid.NewGuid()}/payments"), 404, "not-found");
        await ExpectProblemAsync((await AsAsync(AshaId)).GetAsync($"/v1/platform/companies/{CompanyA}/payments"), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-130")]
    public async Task WrongAmountFutureDateOrMissingKey_StoreNothing()
    {
        var (platform, invoice) = await UnpaidAsync();

        await ExpectProblemAsync(PayAsync(platform, invoice, 1179.99m), 422, "amount-mismatch");
        await ExpectProblemAsync(PayAsync(platform, invoice, 1180m, paidOn: "2026-11-16"), 400, "validation-failed");
        await ExpectProblemAsync(PayAsync(platform, invoice, 1180m, method: "gold"), 400, "malformed-request");
        await ExpectProblemAsync(platform.PostAsJsonAsync(PaymentRoute(invoice), Body(1180m)), 400, "validation-failed");

        Assert.Empty(await HistoryAsync(platform, CompanyA));
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        Assert.Equal(new DateOnly(2026, 12, 14), (await SubscriptionAsync(CompanyA)).EndDate);
        Assert.Empty(await NotificationsAsync(CompanyA));
    }

    [Fact]
    [Trait("Scenario", "BE-T-130")]
    public async Task TheSameKeyTwice_OrParallelRequests_MakeOnePayment()
    {
        var (platform, invoice) = await UnpaidAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PayAsync(platform, invoice, 1180m)));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Created);
        foreach (var refused in answers.Where(a => a.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(refused, 422, "invoice-not-payable");
        }

        Assert.Single(await HistoryAsync(platform, CompanyA));
        Assert.Single(await NotificationsAsync(CompanyA));

        await SubscribeAsync(platform, CompanyB);
        var second = await IssuedAsync(platform, CompanyB, NextDay);
        await IdempotencyAssertions.AssertCreateIsIdempotentAsync(
            platform, PaymentRoute(second), () => JsonContent.Create(Body(1180m)), async () => (await HistoryAsync(platform, CompanyB)).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-130")]
    public async Task AfterARenewal_ThePaymentDoesNotExtendTwice()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        await ApplyAsync(platform, CompanyA, "renew");
        var invoice = Assert.Single(await InvoiceRowsAsync(CompanyA));
        var events = (await EventRowsAsync(CompanyA)).Count;

        await ExpectAsync(PayAsync(platform, invoice.Id, invoice.Total), HttpStatusCode.Created);

        Assert.Equal(NextEnd, (await SubscriptionAsync(CompanyA)).EndDate);
        Assert.Equal(events, (await EventRowsAsync(CompanyA)).Count);
        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-130")]
    public async Task ACompanySuspendedByItsSubscription_IsReactivatedByThePayment()
    {
        var (platform, invoice) = await UnpaidAsync(graceDays: 0);
        SetDay(30);
        await RunExpiryJobAsync();
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        platform = await AsAsync(SuperAdminId);

        await ExpectAsync(PayAsync(platform, invoice, 1180m), HttpStatusCode.Created);

        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
        var subscription = await SubscriptionAsync(CompanyA);
        Assert.Equal((NextEnd, SubscriptionStatus.Active), (subscription.EndDate, subscription.Status));
        await ExpectAsync((await AsAsync(AshaId)).GetAsync("/v1/me"), HttpStatusCode.OK);
        Assert.Contains(await NotificationsAsync(CompanyA), n => n.Type == NotificationType.PaymentReceived);
    }

    [Theory]
    [Trait("Scenario", "BE-T-130")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AManualSuspension_IsNeverLiftedByAPayment(bool suspendedBySubscriptionFirst)
    {
        var (platform, invoice) = await UnpaidAsync(graceDays: 0);
        if (suspendedBySubscriptionFirst)
        {
            SetDay(30);
            await RunExpiryJobAsync();
            platform = await AsAsync(SuperAdminId);
        }

        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);

        await ExpectAsync(PayAsync(platform, invoice, 1180m), HttpStatusCode.Created);

        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Equal(NextEnd, (await SubscriptionAsync(CompanyA)).EndDate);
    }

    /// <summary>The unpaid invoice (1,000 plus 18% tax) of the period after the current one of company A.</summary>
    private async Task<(HttpClient Platform, JsonElement Invoice)> UnpaidAsync(int graceDays = 3)
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA, graceDays: graceDays);
        return (platform, await IssuedAsync(platform, CompanyA, NextDay));
    }

    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    private static string PaymentRoute(JsonElement invoice) => $"{Invoices}/{Id(invoice)}/payments";

    private static object Body(decimal amount, string method = "bank-transfer", string paidOn = "2026-11-15") =>
        new { method, reference = "TEST-REF-1", paidOn, amount };

    private static Task<HttpResponseMessage> PayAsync(
        HttpClient platform, JsonElement invoice, decimal amount, string method = "bank-transfer", string paidOn = "2026-11-15") =>
        PayAsync(platform, Id(invoice), amount, method, paidOn);

    private static Task<HttpResponseMessage> PayAsync(
        HttpClient platform, Guid invoiceId, decimal amount, string method = "bank-transfer", string paidOn = "2026-11-15")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{invoiceId}/payments") { Content = JsonContent.Create(Body(amount, method, paidOn)) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return platform.SendAsync(request);
    }

    private static async Task<List<JsonElement>> HistoryAsync(HttpClient platform, Guid companyId) =>
        [.. (await ExpectAsync(platform.GetAsync($"/v1/platform/companies/{companyId}/payments"), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];

    private Task<Subscription> SubscriptionAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Subscriptions.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.CompanyId == companyId));

    private Task<List<Notification>> NotificationsAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.CompanyId == companyId).ToListAsync());
}
