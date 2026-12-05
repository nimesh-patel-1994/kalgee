using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.Domain.Billing;
using Kalgee.Domain.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>Online payment with a fake gateway; every key and secret is random test data.</summary>
public abstract class OnlinePaymentTestBase : BillingTestBase
{
    protected const string Webhook = "/v1/webhooks/razorpay";

    /// <summary>The subscription assigned on the test day ends on 2026-12-14; this is the next period.</summary>
    protected const string NextDay = "2026-12-15";

    /// <summary>1,000 plus 18% tax.</summary>
    protected const long Paise = 118000;

    protected static readonly DateOnly NextEnd = new(2027, 1, 14);

    protected OnlinePaymentTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected string KeyId { get; } = "rzp_test_" + Random(8);

    protected string KeySecret { get; } = Random(24); // secret-scan:ignore (random)

    protected string WebhookSecret { get; } = Random(24); // secret-scan:ignore (random)

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    }

    protected static string Random(int bytes) => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(bytes));

    protected static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    protected static string OrderRoute(Guid invoiceId) => $"/v1/company/subscription/invoices/{invoiceId}/razorpay-order";

    protected static Task<HttpResponseMessage> OrderAsync(HttpClient client, Guid invoiceId, Guid? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, OrderRoute(invoiceId));
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return client.SendAsync(request);
    }

    protected static async Task<string> OrderedAsync(HttpClient admin, Guid invoiceId) =>
        Text(await ExpectAsync(OrderAsync(admin, invoiceId), HttpStatusCode.Created), "orderId");

    protected async Task SaveRazorpayKeysAsync(HttpClient platform)
    {
        var current = await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK);
        await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new
            {
                version = current.GetProperty("version").GetInt64(),
                secrets = new[]
                {
                    new { name = "razorpayKeyId", value = KeyId },
                    new { name = "razorpayKeySecret", value = KeySecret },
                    new { name = "razorpayWebhookSecret", value = WebhookSecret },
                },
            }),
            HttpStatusCode.OK);
    }

    /// <summary>Billing and keys saved, company A subscribed and holding the unpaid invoice of its next period.</summary>
    protected async Task<(HttpClient Platform, HttpClient Admin, Guid InvoiceId)> UnpaidAsync(int graceDays = 3)
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveBillingAsync(platform);
        await SaveRazorpayKeysAsync(platform);
        await SubscribeAsync(platform, CompanyA, graceDays: graceDays);
        var invoiceId = Id(await IssuedAsync(platform, CompanyA, NextDay));
        return (platform, await AsAsync(AshaId), invoiceId);
    }

    protected static string Event(
        string type, string orderId, string paymentId = "pay_test0001", long amount = Paise, string currency = "INR", string note = "none") =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["entity"] = "event",
            ["event"] = type,
            ["payload"] = new
            {
                payment = new
                {
                    entity = new Dictionary<string, object> { ["id"] = paymentId, ["order_id"] = orderId, ["amount"] = amount, ["currency"] = currency, ["notes"] = note },
                },
            },
        });

    protected string Sign(string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookSecret), Encoding.UTF8.GetBytes(body)));

    /// <summary>A delivery as Razorpay sends it: anonymous, signed unless another signature is given.</summary>
    protected async Task<HttpResponseMessage> DeliverAsync(string body, string? eventId = null, string? signature = null)
    {
        using var client = Anonymous();
        using var request = new HttpRequestMessage(HttpMethod.Post, Webhook) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Razorpay-Signature", signature ?? Sign(body));
        request.Headers.Add("X-Razorpay-Event-Id", eventId ?? "evt_" + Random(8));
        return await client.SendAsync(request);
    }

    protected async Task DeliveredAsync(string body, string? eventId = null) =>
        await ExpectAsync(DeliverAsync(body, eventId), HttpStatusCode.OK);

    protected Task<List<SubscriptionPayment>> PaymentRowsAsync() => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().SubscriptionPayments.IgnoreQueryFilters().AsNoTracking()
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).ToListAsync());

    protected Task<List<WebhookEvent>> WebhookRowsAsync() => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().WebhookEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync());

    protected Task<Subscription> SubscriptionOfAAsync() => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Subscriptions.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.CompanyId == CompanyA));
}
