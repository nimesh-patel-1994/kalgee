using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Helpers of the WB-2.1.4 tests: suppliers, bills, returns and payments through the API. Test data only.</summary>
public abstract class PayablesTestBase : StockTestBase
{
    protected const string Bills = "/v1/purchase-bills";
    protected const string DebitNotes = "/v1/debit-notes";
    protected const string Payments = "/v1/supplier-payments";

    protected PayablesTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected string Today => Factory.Clock.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    protected string DaysAgo(int days) => Factory.Clock.UtcNow.AddDays(-days).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["CompanyRateLimit:Burst"] = "10000";
    }

    protected static decimal Dec(JsonElement element, string property) => element.GetProperty(property).GetDecimal();

    protected static async Task<Guid> SupplierAsync(HttpClient admin, string state = "24", string name = "Sample Mills", int termsDays = 0, string? gstin = null) =>
        IdOf(await CreateAsync(admin, "/v1/suppliers", new { name, stateCode = state, paymentTermsDays = termsDays, gstin }));

    /// <summary>A bill dated <paramref name="billDate"/> (default today) for direct stock of a raw material or a product.</summary>
    protected object Direct(Guid supplierId, string supplierBillNumber, string? billDate = null, params object[] lines) =>
        new { supplierId, supplierBillNumber, billDate = billDate ?? Today, lines };

    protected static Task<HttpResponseMessage> CreateBill(HttpClient client, object body) => SendWithKeyAsync(client, Bills, body, Guid.NewGuid());

    protected static Task<JsonElement> BilledAsync(HttpClient client, object body) => ExpectAsync(CreateBill(client, body), HttpStatusCode.Created);

    /// <summary>A direct bill of one raw material line; returns the bill.</summary>
    protected Task<JsonElement> BillAsync(HttpClient admin, Guid supplier, string number, Guid item, decimal quantity, decimal rate, decimal igst = 0, string? billDate = null) =>
        BilledAsync(admin, Direct(supplier, number, billDate, new { stockItemId = item, quantity, rate, igstRate = igst }));

    protected static object ReturnBody(JsonElement bill, decimal quantity, int line = 0, string reason = "Damaged in transit") => new
    {
        purchaseBillId = IdOf(bill),
        reason,
        lines = new[] { new { purchaseBillLineId = bill.GetProperty("lines")[line].GetProperty("id").GetGuid(), quantity } },
    };

    protected static Task<HttpResponseMessage> ReturnAsync(HttpClient client, JsonElement bill, decimal quantity) =>
        SendWithKeyAsync(client, DebitNotes, ReturnBody(bill, quantity), Guid.NewGuid());

    protected static Task<HttpResponseMessage> PayAsync(HttpClient client, Guid supplier, decimal amount, params (Guid Bill, decimal Amount)[] allocations) =>
        SendWithKeyAsync(
            client,
            Payments,
            new { supplierId = supplier, amount, mode = "bank", reference = "UTR-1", allocations = allocations.Select(a => new { purchaseBillId = a.Bill, amount = a.Amount }) },
            Guid.NewGuid());

    protected static Task<JsonElement> PaidAsync(HttpClient client, Guid supplier, decimal amount, params (Guid Bill, decimal Amount)[] allocations) =>
        ExpectAsync(PayAsync(client, supplier, amount, allocations), HttpStatusCode.Created);

    protected static Task<HttpResponseMessage> AllocateAsync(HttpClient client, JsonElement payment, params (Guid Bill, decimal Amount)[] allocations) =>
        SendWithKeyAsync(
            client,
            $"{Payments}/{IdOf(payment)}/allocations",
            new { allocations = allocations.Select(a => new { purchaseBillId = a.Bill, amount = a.Amount }) },
            Guid.NewGuid());

    protected static Task<JsonElement> GetAsync(HttpClient client, string url) => ExpectAsync(client.GetAsync(url), HttpStatusCode.OK);

    protected static async Task<JsonElement> ApprovedAsync(HttpClient admin, Guid supplier, params (Guid Item, decimal Quantity, decimal Rate)[] lines)
    {
        var draft = await ExpectAsync(
            PostAsync(admin, "/v1/purchase-orders", new { supplierId = supplier, lines = lines.Select(l => new { stockItemId = l.Item, quantity = l.Quantity, rate = l.Rate, igstRate = 0 }) }),
            HttpStatusCode.Created);
        return await ExpectAsync(SendWithKeyAsync(admin, $"/v1/purchase-orders/{IdOf(draft)}/submit", new { version = VersionOf(draft) }, Guid.NewGuid()), HttpStatusCode.OK);
    }

    /// <summary>A receipt of the order's first line.</summary>
    protected static Task<JsonElement> ReceivedAsync(HttpClient admin, JsonElement order, decimal quantity) =>
        ExpectAsync(
            SendWithKeyAsync(
                admin,
                "/v1/goods-receipts",
                new { purchaseOrderId = IdOf(order), lines = new[] { new { purchaseOrderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity } } },
                Guid.NewGuid()),
            HttpStatusCode.Created);

    /// <summary>A bill of the receipt's first line at <paramref name="rate"/> and <paramref name="igst"/> percent.</summary>
    protected object OnReceipt(Guid supplierId, string supplierBillNumber, JsonElement receipt, decimal quantity, decimal rate, decimal igst = 0) => new
    {
        supplierId,
        supplierBillNumber,
        billDate = Today,
        goodsReceiptId = IdOf(receipt),
        lines = new[] { new { goodsReceiptLineId = receipt.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity, rate, igstRate = igst } },
    };

    /// <summary>Two requests released together; their responses (disposed by the caller).</summary>
    protected static async Task<HttpResponseMessage[]> TogetherAsync(Func<int, Task<HttpResponseMessage>> send)
    {
        using var barrier = new Barrier(2);
        return await Task.WhenAll(Enumerable.Range(0, 2).Select(n => Task.Run(() =>
        {
            barrier.SignalAndWait();
            return send(n);
        })));
    }

    /// <summary>The status codes of <see cref="TogetherAsync"/> in order, the responses disposed.</summary>
    protected static async Task<HttpStatusCode[]> StatusesTogetherAsync(Func<int, Task<HttpResponseMessage>> send)
    {
        var responses = await TogetherAsync(send);
        var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        return statuses;
    }
}
