using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Stock;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>Helpers of the sales invoice tests (TS-030): a stocked product, customers, lines and invoices through the API. Test data only.</summary>
public abstract class SalesTestBase : StockTestBase
{
    protected const string Invoices = "/v1/sales-invoices";
    protected const string Preview = "/v1/sales-invoices/preview";
    protected const string Customers = "/v1/customers";
    protected const string Sellable = "/v1/sales/products";
    protected const string Receipts = "/v1/customer-receipts";
    protected const string SyncUrl = "/v1/sync/sales-invoices";

    protected SalesTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["CompanyRateLimit:Burst"] = "10000";
    }

    /// <summary>A stocked product and the ids of its batches by number.</summary>
    protected sealed record Goods(Guid ProductId, Guid StockItemId, IReadOnlyDictionary<string, Guid> Batches);

    protected string Today => Factory.Clock.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    protected void SetDay(int year, int month, int day) => Factory.Clock.UtcNow = new DateTimeOffset(year, month, day, 10, 0, 0, TimeSpan.Zero);

    protected static object Held(string number, decimal quantity, string expiry = "2030-12-31", decimal sellingPrice = 100, decimal mrp = 200) =>
        new { number, quantity, unitCost = 10, expiryDate = expiry, sellingPrice, mrp };

    /// <summary>A product on 12 % tax (the company default of the tests) with opening stock of the batches.</summary>
    protected async Task<Goods> GoodsAsync(HttpClient admin, string sku, params object[] batches)
    {
        var (_, product, stockItemId) = await ProductAsync(sku, admin: admin);
        var item = await OpenedAsync(admin, stockItemId, batches.Length == 0 ? [Held("B1", 50)] : batches);
        return new Goods(
            IdOf(product),
            stockItemId,
            item.GetProperty("holdings").EnumerateArray().ToDictionary(h => h.GetProperty("number").GetString()!, IdOf));
    }

    private static async Task<JsonElement> OpenedAsync(HttpClient admin, Guid stockItemId, object[] batches)
    {
        using var response = await SendWithKeyAsync(admin, Opening, new { stockItemId, lines = batches }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ItemAsync(admin, stockItemId);
    }

    protected static object Line(Guid productId, decimal quantity, Guid? batchId = null, decimal? rate = null, decimal? discount = null) =>
        new { productId, quantity, batchId, rate, discount };

    /// <summary>A bill request; tests add or change the members they test.</summary>
    protected static Dictionary<string, object?> Bill(params object[] lines) => new() { ["billType"] = "cash", ["lines"] = lines };

    protected static Dictionary<string, object?> With(Dictionary<string, object?> body, string name, object? value) =>
        new(body) { [name] = value };

    protected static Task<HttpResponseMessage> CreateInvoice(HttpClient client, object body, Guid? key = null) =>
        SendWithKeyAsync(client, Invoices, body, key ?? Guid.NewGuid());

    protected static Task<JsonElement> InvoicedAsync(HttpClient client, object body) => ExpectAsync(CreateInvoice(client, body), HttpStatusCode.Created);

    protected static Task<JsonElement> PreviewedAsync(HttpClient client, object body) =>
        ExpectAsync(client.PostAsJsonAsync(Preview, body), HttpStatusCode.OK);

    protected static Task<JsonElement> GetAsync(HttpClient client, string url) => ExpectAsync(client.GetAsync(url), HttpStatusCode.OK);

    protected static async Task<JsonElement> CustomerAsync(HttpClient admin, string name = "Sample Stores", string state = "24", string? gstin = null, int termsDays = 0) =>
        await ExpectAsync(
            admin.PostAsJsonAsync(Customers, new { name, stateCode = gstin is null ? state : null, gstin, paymentTermsDays = termsDays }),
            HttpStatusCode.Created);

    /// <summary>A bill on credit to a customer.</summary>
    protected static Dictionary<string, object?> CreditBill(Guid customerId, params object[] lines) =>
        With(With(Bill(lines), "billType", "credit"), "customerId", customerId);

    protected static Task<HttpResponseMessage> ReceiveAsync(HttpClient client, Guid customerId, decimal amount, string mode = "upi", params (Guid Invoice, decimal Amount)[] allocations) =>
        SendWithKeyAsync(
            client,
            Receipts,
            new { customerId, amount, mode, reference = "REF-1", allocations = allocations.Select(a => new { salesInvoiceId = a.Invoice, amount = a.Amount }) },
            Guid.NewGuid());

    protected static Task<JsonElement> ReceivedAsync(HttpClient client, Guid customerId, decimal amount, string mode = "upi", params (Guid Invoice, decimal Amount)[] allocations) =>
        ExpectAsync(ReceiveAsync(client, customerId, amount, mode, allocations), HttpStatusCode.Created);

    protected static Task<HttpResponseMessage> SettleAsync(HttpClient client, JsonElement receipt, params (Guid Invoice, decimal Amount)[] allocations) =>
        SendWithKeyAsync(
            client,
            $"{Receipts}/{IdOf(receipt)}/allocations",
            new { allocations = allocations.Select(a => new { salesInvoiceId = a.Invoice, amount = a.Amount }) },
            Guid.NewGuid());

    /// <summary>Requests released together; their responses (disposed by the caller).</summary>
    protected static async Task<HttpResponseMessage[]> TogetherAsync(Func<int, Task<HttpResponseMessage>> send, int count = 2)
    {
        using var barrier = new Barrier(count);
        return await Task.WhenAll(Enumerable.Range(0, count).Select(n => Task.Run(() =>
        {
            barrier.SignalAndWait();
            return send(n);
        })));
    }

    protected static Task<HttpResponseMessage> SyncAsync(HttpClient client, params object[] items) =>
        client.PostAsJsonAsync(SyncUrl, new { deviceLabel = "Test phone", items });

    protected static object Queued(Guid clientId, object invoice, DateTimeOffset deviceCreatedAt, string? provisionalNumber = null, string kind = "sales-invoice") =>
        new { kind, clientId, provisionalNumber, deviceCreatedAt, invoice };

    protected static string Gstin(string state) => TestCompanies.Gstin(state, "ABCDE1234F");

    /// <summary>A refused request: the status, the code and the problem itself.</summary>
    protected static async Task<JsonElement> RefusedAsync(Task<HttpResponseMessage> send, int status, string code)
    {
        using var response = await send;
        await AssertProblemAsync(response, status, code);
        return await ReadJsonAsync(response);
    }

    protected static decimal Dec(JsonElement element, string property) => element.GetProperty(property).GetDecimal();

    protected static JsonElement[] Lines(JsonElement invoice) => [.. invoice.GetProperty("lines").EnumerateArray()];

    protected async Task<int> CountAsync(string sql) => int.Parse(await ScalarAsync($"select count(*)::text from {sql}"), CultureInfo.InvariantCulture);
}
