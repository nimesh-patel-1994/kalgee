using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Billing;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>The Razorpay order of an invoice (TS-022 steps 1 and 2, REQ-011).</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class RazorpayOrderTests : OnlinePaymentTestBase
{
    public RazorpayOrderTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task OwnInvoice_GetsAnOrderForTheServerAmount_AndARepeatReusesIt()
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        var key = Guid.NewGuid();

        var order = await ExpectAsync(OrderAsync(admin, invoiceId, key), HttpStatusCode.Created);

        var number = Text(await ExpectAsync(platform.GetAsync($"{Invoices}/{invoiceId}"), HttpStatusCode.OK), "number");
        Assert.Equal(
            ("order_test0001", KeyId, Paise, "INR", number),
            (Text(order, "orderId"), Text(order, "keyId"), order.GetProperty("amountPaise").GetInt64(), Text(order, "currency"), Text(order, "invoiceNumber")));
        Assert.DoesNotContain(KeySecret, order.GetRawText(), StringComparison.Ordinal);
        var call = Assert.Single(Factory.Gateway.Calls);
        Assert.Equal((KeyId, KeySecret, Paise, "INR", number), (call.Keys.KeyId, call.Keys.KeySecret, call.AmountPaise, call.Currency, call.Receipt));
        var row = Assert.Single(await PaymentRowsAsync());
        Assert.Equal(
            (CompanyA, invoiceId, PaymentChannel.Razorpay, PaymentStatus.Created, 1180m, "order_test0001"),
            (row.CompanyId, row.InvoiceId, row.Channel, row.Status, row.Amount, row.RazorpayOrderId));

        // The same key replays; a new key finds the open order. A body cannot change the amount.
        Assert.True(JsonElement.DeepEquals(order, await ExpectAsync(OrderAsync(admin, invoiceId, key), HttpStatusCode.Created)));
        Assert.Equal("order_test0001", await OrderedAsync(admin, invoiceId));
        using var withAmount = new HttpRequestMessage(HttpMethod.Post, OrderRoute(invoiceId)) { Content = JsonContent.Create(new { amountPaise = 1 }) };
        withAmount.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(Paise, (await ExpectAsync(admin.SendAsync(withAmount), HttpStatusCode.Created)).GetProperty("amountPaise").GetInt64());
        Assert.Single(Factory.Gateway.Calls);
        Assert.Single(await PaymentRowsAsync());

        // Asking for an order pays nothing.
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        var history = await ExpectAsync(platform.GetAsync($"/v1/platform/companies/{CompanyA}/payments"), HttpStatusCode.OK);
        var open = Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.Equal(("razorpay", "created"), (Text(open, "channel"), Text(open, "status")));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(KeySecret, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task ParallelRequests_OpenOneOrder()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();

        var orders = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => OrderedAsync(admin, invoiceId)));

        Assert.Single(orders.Distinct());
        Assert.Single(Factory.Gateway.Calls);
        Assert.Single(await PaymentRowsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task AnotherCompanysInvoice_AndOtherCallers_AreRefused()
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();

        await ExpectProblemAsync(OrderAsync(await AsAsync(ChitraId), invoiceId), 404, "not-found");
        await ExpectProblemAsync(OrderAsync(admin, Guid.NewGuid()), 404, "not-found");
        await ExpectProblemAsync(OrderAsync(platform, invoiceId), 403, "forbidden");
        await ExpectProblemAsync(OrderAsync((await LoginAsAsync(platform, CompanyA)).Client, invoiceId), 403, "forbidden");
        await ExpectProblemAsync(OrderAsync(Anonymous(), invoiceId), 401, "unauthenticated");
        await ExpectProblemAsync(admin.PostAsync(OrderRoute(invoiceId), null), 400, "validation-failed");

        Assert.Empty(Factory.Gateway.Calls);
        Assert.Empty(await PaymentRowsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task APaidInvoice_IsNotPayable()
    {
        var (platform, admin, invoiceId) = await UnpaidAsync();
        using var payment = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { method = "cash", reference = "TEST-REF-1", paidOn = "2026-11-15", amount = 1180 }),
        };
        payment.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(platform.SendAsync(payment), HttpStatusCode.Created);

        await ExpectProblemAsync(OrderAsync(admin, invoiceId), 422, "invoice-not-payable");

        Assert.Empty(Factory.Gateway.Calls);
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task WithoutAllThreeKeys_OnlinePaymentIsNotConfigured()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, CompanyA);
        var invoiceId = Id(await IssuedAsync(platform, CompanyA, NextDay));
        var admin = await AsAsync(AshaId);

        await ExpectProblemAsync(OrderAsync(admin, invoiceId), 422, "online-payment-not-configured");
        var current = await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK);
        await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new
            {
                version = current.GetProperty("version").GetInt64(),
                secrets = new[] { new { name = "razorpayKeyId", value = KeyId }, new { name = "razorpayKeySecret", value = KeySecret } },
            }),
            HttpStatusCode.OK);
        // No webhook secret yet, so a payment could not be confirmed.
        await ExpectProblemAsync(OrderAsync(admin, invoiceId), 422, "online-payment-not-configured");
        Assert.Empty(Factory.Gateway.Calls);

        await SaveRazorpayKeysAsync(platform);
        await ExpectAsync(OrderAsync(admin, invoiceId), HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "BE-T-131")]
    public async Task AGatewayFailure_Answers502_StoresNothing_AndCanBeRetried()
    {
        var (_, admin, invoiceId) = await UnpaidAsync();
        Factory.Gateway.Fails = true;
        var key = Guid.NewGuid();

        await ExpectProblemAsync(OrderAsync(admin, invoiceId, key), 502, "payment-gateway-error");

        Assert.Empty(await PaymentRowsAsync());
        Assert.Equal(InvoiceStatus.Issued, Assert.Single(await InvoiceRowsAsync(CompanyA)).Status);
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains("Unhandled exception", StringComparison.Ordinal));
        Factory.Gateway.Fails = false;
        // The failed request released its key.
        await ExpectAsync(OrderAsync(admin, invoiceId, key), HttpStatusCode.Created);
        Assert.Single(await PaymentRowsAsync());
    }
}
