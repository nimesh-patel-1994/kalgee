using System.Net;
using System.Net.Http.Json;
using System.Text;

using Kalgee.Application.Common;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>The signed Razorpay webhook (TS-022 step 4, SEC-BE-011, AC WB-1.2.3 #1 and #2). The test signs its own events.</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class RazorpayWebhookTests : OnlinePaymentTestBase
{
    public RazorpayWebhookTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "BE-T-083")]
    [InlineData("payment.captured")]
    [InlineData("order.paid")]
    public async Task ASignedPayment_PaysTheInvoice_AndExtendsTheSubscription(string type)
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        var eventId = "evt_" + Random(8);

        await DeliveredAsync(Event(type, orderId), eventId);

        var invoice = Assert.Single(await InvoiceRowsAsync(CompanyA));
        Assert.Equal((InvoiceStatus.Paid, Factory.Clock.UtcNow), (invoice.Status, invoice.PaidAt));
        var payment = Assert.Single(await PaymentRowsAsync());
        Assert.Equal(
            (PaymentStatus.Paid, orderId, "pay_test0001", "pay_test0001", invoice.PaidAt),
            (payment.Status, payment.RazorpayOrderId, payment.RazorpayPaymentId, payment.Reference, payment.PaidAt));
        var subscription = await SubscriptionOfAAsync();
        Assert.Equal((NextEnd, SubscriptionStatus.Active), (subscription.EndDate, subscription.Status));
        var history = (await EventRowsAsync(CompanyA))[^1];
        Assert.Equal(("payment", null), (history.Action, history.ActorUserId));
        var recorded = Assert.Single(await WebhookRowsAsync());
        Assert.Equal((eventId, type, WebhookOutcome.Paid), (recorded.EventId, recorded.EventType, recorded.Outcome));
        Assert.Single(Factory.Emails.Sent, m => m.Template == EmailTemplate.Notification && m.To == EmailA);
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "subscriptionPayment" && a.Action == "update" && a.ActorRoleKind == AuditActorKind.Anonymous);
        var listed = await ExpectAsync(platform.GetAsync($"/v1/platform/companies/{CompanyA}/payments"), HttpStatusCode.OK);
        var row = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal(("razorpay", "paid", "pay_test0001"), (Text(row, "channel"), Text(row, "status"), Text(row, "reference")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-083")]
    public async Task AWrongSignature_IsRefusedAndRecorded_AndChangesNothing()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        var body = Event("payment.captured", orderId, note: "private-marker-text");
        var signedWithAnotherSecret = Convert.ToHexStringLower(
            System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(Random(24)), Encoding.UTF8.GetBytes(body)));

        // Another secret, the signature of other bytes, no hexadecimal, the wrong length.
        foreach (var signature in new[] { signedWithAnotherSecret, Sign(body + " "), new string('z', 64), "abc" })
        {
            await ExpectProblemAsync(DeliverAsync(body, signature: signature), 400, "invalid-signature");
        }

        await ExpectProblemAsync(DeliverAsync(body, signature: string.Empty), 400, "validation-failed");
        await ExpectProblemAsync(DeliverAsync(body, eventId: new string('e', 101)), 400, "validation-failed");

        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        Assert.Equal(PaymentStatus.Created, Assert.Single(await PaymentRowsAsync()).Status);
        Assert.Empty(await WebhookRowsAsync());
        var refused = (await AuditRowsAsync()).Where(a => a.Action == "webhook-rejected").ToList();
        Assert.Equal(4, refused.Count);
        Assert.All(refused, a =>
        {
            Assert.Equal(("razorpayWebhook", AuditActorKind.Anonymous), (a.EntityType, a.ActorRoleKind));
            Assert.DoesNotContain("private-marker-text", a.Changes!, StringComparison.Ordinal);
            Assert.DoesNotContain(orderId, a.Changes!, StringComparison.Ordinal);
        });
        Assert.Contains(Factory.Logs.Entries, e => e.Contains("Razorpay webhook rejected", StringComparison.Ordinal));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains("private-marker-text", StringComparison.Ordinal));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(WebhookSecret, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-083")]
    public async Task WithoutAWebhookSecret_NothingIsAccepted()
    {
        await ExpectProblemAsync(DeliverAsync(Event("payment.captured", "order_test0001")), 400, "invalid-signature");

        Assert.Empty(await WebhookRowsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-083")]
    public async Task ARepeatedOrParallelDelivery_CountsOnce()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        var events = (await EventRowsAsync(CompanyA)).Count;
        var captured = Event("payment.captured", orderId);
        var paid = Event("order.paid", orderId);

        // The same event four times and the other event of the same payment, all at once.
        var answers = await Task.WhenAll(
            DeliverAsync(captured, "evt_one"), DeliverAsync(captured, "evt_one"), DeliverAsync(paid, "evt_two"),
            DeliverAsync(captured, "evt_one"), DeliverAsync(paid, "evt_two"));
        await DeliveredAsync(captured, "evt_one");
        // A captured body replayed under an id the gateway never used.
        await DeliveredAsync(captured, "evt_replayed");

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        Assert.Equal(PaymentStatus.Paid, Assert.Single(await PaymentRowsAsync()).Status);
        Assert.Equal(events + 1, (await EventRowsAsync(CompanyA)).Count);
        Assert.Equal(NextEnd, (await SubscriptionOfAAsync()).EndDate);
        Assert.Single(Factory.Emails.Sent, m => m.Template == EmailTemplate.Notification);
        var recorded = await WebhookRowsAsync();
        Assert.Equal(["evt_one", "evt_replayed", "evt_two"], recorded.Select(e => e.EventId).Order(StringComparer.Ordinal));
        Assert.Single(recorded, e => e.Outcome == WebhookOutcome.Paid);
    }

    [Fact]
    [Trait("Scenario", "BE-T-083")]
    public async Task ACompanySuspendedByItsSubscription_IsReactivatedByTheWebhook()
    {
        var (_, admin, invoiceId) = await UnpaidAsync(graceDays: 0);
        var orderId = await OrderedAsync(admin, invoiceId);
        SetDay(30);
        await RunExpiryJobAsync();
        Assert.Equal(CompanyStatus.Suspended, (await CompanyRowAsync(CompanyA)).Status);

        await DeliveredAsync(Event("payment.captured", orderId));

        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);
        Assert.Equal(NextEnd, (await SubscriptionOfAAsync()).EndDate);
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task EventsThatDoNotMatch_AreIgnored_AndRecorded()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);

        await DeliveredAsync(Event("payment.captured", orderId, amount: Paise - 1));
        await DeliveredAsync(Event("order.paid", orderId, currency: "USD"));
        await DeliveredAsync(Event("payment.captured", "order_unknown"));
        await DeliveredAsync(Event("payment.failed", "order_unknown"));
        await DeliveredAsync(Event("refund.created", orderId));
        await DeliveredAsync("""{"event":"payment.captured","payload":{"payment":{"entity":{"amount":"118000"}}}}""");

        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        var payment = Assert.Single(await PaymentRowsAsync());
        Assert.Equal((PaymentStatus.Created, null), (payment.Status, payment.RazorpayPaymentId));
        var recorded = await WebhookRowsAsync();
        Assert.Equal(6, recorded.Count);
        Assert.All(recorded, e => Assert.Equal(WebhookOutcome.Ignored, e.Outcome));
        Assert.Contains(Factory.Logs.Entries, e => e.Contains("do not match", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task AFailedPayment_AllowsANewOrder_AndASecondCaptureIsExcess()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var first = await OrderedAsync(admin, invoiceId);

        await DeliveredAsync(Event("payment.failed", first, "pay_failed"));

        Assert.Equal(PaymentStatus.Failed, Assert.Single(await PaymentRowsAsync()).Status);
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        var second = await OrderedAsync(admin, invoiceId);
        Assert.NotEqual(first, second);

        await DeliveredAsync(Event("payment.captured", second, "pay_second"));
        var end = (await SubscriptionOfAAsync()).EndDate;
        // A late failure changes nothing; a second capture of the same order and one of the older order are to be refunded.
        await DeliveredAsync(Event("payment.failed", second, "pay_late"));
        await DeliveredAsync(Event("payment.captured", second, "pay_again"));
        await DeliveredAsync(Event("payment.captured", first, "pay_older"));
        await DeliveredAsync(Event("payment.captured", second, "pay_again"));

        var rows = (await PaymentRowsAsync()).ToDictionary(p => p.RazorpayPaymentId!);
        Assert.Equal(["pay_again", "pay_older", "pay_second"], rows.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((PaymentStatus.Paid, second), (rows["pay_second"].Status, rows["pay_second"].RazorpayOrderId));
        Assert.Equal((PaymentStatus.Excess, null, 1180m), (rows["pay_again"].Status, rows["pay_again"].RazorpayOrderId, rows["pay_again"].Amount));
        Assert.Equal((PaymentStatus.Excess, first), (rows["pay_older"].Status, rows["pay_older"].RazorpayOrderId));
        Assert.Equal((NextEnd, NextEnd), (end, (await SubscriptionOfAAsync()).EndDate));
        Assert.Equal(
            [WebhookOutcome.Failed, WebhookOutcome.Paid, WebhookOutcome.Ignored, WebhookOutcome.Excess, WebhookOutcome.Excess, WebhookOutcome.Ignored],
            (await WebhookRowsAsync()).OrderBy(e => e.ReceivedAt).ThenBy(e => e.Id).Select(e => e.Outcome));
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task ASuccessAfterAFailureOnTheSameOrder_Pays()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        await DeliveredAsync(Event("payment.failed", orderId, "pay_failed"));

        await DeliveredAsync(Event("payment.captured", orderId, "pay_good"));

        Assert.Equal(PaymentStatus.Paid, Assert.Single(await PaymentRowsAsync()).Status);
        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task ACaptureForAnInvoicePaidByHand_IsExcess()
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        using var manual = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { method = "cash", reference = "TEST-REF-1", paidOn = "2026-11-15", amount = 1180 }),
        };
        manual.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(platform.SendAsync(manual), HttpStatusCode.Created);
        var events = (await EventRowsAsync(CompanyA)).Count;

        await DeliveredAsync(Event("payment.captured", orderId));

        Assert.Equal(PaymentStatus.Excess, (await PaymentRowsAsync()).Single(p => p.RazorpayOrderId == orderId).Status);
        Assert.Equal(events, (await EventRowsAsync(CompanyA)).Count);
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task AFailureWhileProcessing_Answers500_RecordsNothing_AndTheRedeliveryPays()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        var body = Event("payment.captured", orderId);
        await Factory.ExecuteAsOwnerAsync("""
            create function fail_for_test() returns trigger language plpgsql as $$ begin raise exception 'test failure'; end $$;
            create trigger trg_fail_for_test before insert on notifications for each row execute function fail_for_test();
            """);

        await ExpectProblemAsync(DeliverAsync(body, "evt_retry"), 500, "internal-error");

        Assert.Empty(await WebhookRowsAsync());
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        Assert.Equal(PaymentStatus.Created, Assert.Single(await PaymentRowsAsync()).Status);
        await Factory.ExecuteAsOwnerAsync("drop trigger trg_fail_for_test on notifications");

        await DeliveredAsync(body, "evt_retry");

        Assert.Equal(InvoiceStatus.Paid, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task TooLargeOrUnreadableBodies_AreRefused_AndNothingOfABodyOrSecretIsLogged()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        var orderId = await OrderedAsync(admin, invoiceId);
        var large = Event("payment.captured", orderId, note: new string('x', 64 * 1024));

        await ExpectProblemAsync(DeliverAsync(large), 413, "payload-too-large");
        using (var chunked = new HttpRequestMessage(HttpMethod.Post, Webhook) { Content = new StreamContent(new UnknownLengthStream(Encoding.UTF8.GetBytes(large))) })
        {
            chunked.Content.Headers.ContentType = new("application/json");
            await ExpectProblemAsync(Anonymous().SendAsync(chunked), 413, "payload-too-large");
        }

        await ExpectProblemAsync(DeliverAsync("not json private-marker-text"), 400, "validation-failed");
        await ExpectProblemAsync(DeliverAsync("""["private-marker-text"]"""), 400, "validation-failed");
        await DeliveredAsync(Event("payment.captured", orderId, note: "private-marker-text"));

        Assert.Single(await WebhookRowsAsync());
        foreach (var hidden in new[] { "private-marker-text", WebhookSecret, KeySecret })
        {
            Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(hidden, StringComparison.Ordinal));
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-132")]
    public async Task TooManyDeliveriesFromOneAddress_AreLimited()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 121; i++)
        {
            using var response = await DeliverAsync("{}", signature: "00");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(120, statuses.Count(s => s == HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    /// <summary>A body sent without a length.</summary>
    private sealed class UnknownLengthStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
