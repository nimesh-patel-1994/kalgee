using System.Globalization;
using System.Net;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using UglyToad.PdfPig;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>Helpers of the credit note and delivery challan tests (TS-033): returns, challans and the numbers behind them. Test data only.</summary>
public abstract class ReturnsTestBase : SalesTestBase
{
    protected const string CreditNotes = "/v1/credit-notes";
    protected const string Challans = "/v1/delivery-challans";
    protected const string TaxSummary = "/v1/sales/tax-summary";

    protected ReturnsTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>A customer with a GSTIN of the company's state: the bill is B2B, within the state (CGST and SGST).</summary>
    protected static Task<JsonElement> BusinessAsync(HttpClient admin, string name = "Beta Traders") => CustomerAsync(admin, name, gstin: Gstin("24"));

    protected static Guid LineIdOf(JsonElement invoice, int index = 0) => IdOf(Lines(invoice)[index]);

    protected static Task<HttpResponseMessage> ReturnAsync(
        HttpClient client, JsonElement invoice, decimal quantity, bool restock = true, int line = 0, string? noteDate = null, Guid? key = null, string reason = "Customer returned the goods") =>
        SendWithKeyAsync(
            client,
            CreditNotes,
            new { salesInvoiceId = IdOf(invoice), noteDate, reason, lines = new[] { new { salesInvoiceLineId = LineIdOf(invoice, line), quantity, restock } } },
            key ?? Guid.NewGuid());

    protected static Task<JsonElement> ReturnedAsync(HttpClient client, JsonElement invoice, decimal quantity, bool restock = true, int line = 0, string? noteDate = null) =>
        ExpectAsync(ReturnAsync(client, invoice, quantity, restock, line, noteDate), HttpStatusCode.Created);

    protected static Task<HttpResponseMessage> SendChallanAsync(
        HttpClient client, string purpose, Guid? customerId, object[] lines, string? consigneeName = null, Guid? key = null, string? challanDate = null) =>
        SendWithKeyAsync(
            client,
            Challans,
            new { purpose, customerId, consigneeName, consigneeAddress = consigneeName is null ? null : "Stall 4, Exhibition Ground", challanDate, notes = "For the show", lines },
            key ?? Guid.NewGuid());

    protected static Task<JsonElement> ChallanedAsync(HttpClient client, Guid? customerId, params object[] lines) =>
        ExpectAsync(SendChallanAsync(client, "on-approval", customerId, lines, customerId is null ? "Walk-in buyer" : null), HttpStatusCode.Created);

    protected static object Sent(Guid productId, decimal quantity, Guid? batchId = null) => new { productId, quantity, batchId };

    protected static Dictionary<string, object?> ChallanBill(JsonElement challan, Guid? customerId, params (int Line, decimal Quantity)[] lines) =>
        new()
        {
            ["billType"] = customerId is null ? "cash" : "credit",
            ["customerId"] = customerId,
            ["deliveryChallanId"] = IdOf(challan),
            ["lines"] = lines.Select(l => new { deliveryChallanLineId = IdOf(challan.GetProperty("lines")[l.Line]), quantity = l.Quantity }).ToArray(),
        };

    protected static Task<HttpResponseMessage> ReturnStockAsync(HttpClient client, JsonElement challan, params (int Line, decimal Quantity)[] lines) =>
        SendWithKeyAsync(
            client,
            $"{Challans}/{IdOf(challan)}/returns",
            new { lines = lines.Select(l => new { deliveryChallanLineId = IdOf(challan.GetProperty("lines")[l.Line]), quantity = l.Quantity }) },
            Guid.NewGuid());

    protected async Task<decimal> BatchQuantityAsync(Guid batchId) =>
        decimal.Parse(await ScalarAsync($"select qty_on_hand::text from stock_batches where id = '{batchId}'"), CultureInfo.InvariantCulture);

    protected Task<int> MovementsAsync(string sourceType, Guid sourceId) =>
        CountAsync($"stock_movements where source_type = '{sourceType}' and source_id = '{sourceId}'");

    /// <summary>The words of all pages of a PDF.</summary>
    protected static async Task<string> PdfTextAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        return string.Join(' ', pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    protected static (decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst, decimal Total) Totals(JsonElement document) =>
        (Dec(document, "taxableTotal"), Dec(document, "cgstTotal"), Dec(document, "sgstTotal"), Dec(document, "igstTotal"), Dec(document, "grandTotal"));
}
