using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Domain.Stock;
using Kalgee.IntegrationTests.Products;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Stock;

/// <summary>Helpers of the stock engine tests (TS-017): a stocked product, a raw material, postings and the ledger. Test data only.</summary>
public abstract class StockTestBase : ProductTestBase
{
    protected const string Opening = "/v1/stock/opening";
    protected const string Adjustments = "/v1/stock/adjustments";
    protected const string Approvals = "/v1/approvals";

    protected StockTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected static string ItemPath(Guid stockItemId) => $"/v1/stock/items/{stockItemId}";

    /// <summary>A product of company A (unit with the given decimals, MRP 100, selling 95) and the id of its stock item.</summary>
    protected async Task<(HttpClient Admin, JsonElement Product, Guid StockItemId)> ProductAsync(string sku = "SKU-1", int decimals = 0, HttpClient? admin = null)
    {
        admin ??= await AsAsync(AshaId);
        var unitId = await UnitIdAsync(admin, decimals);
        var category = await CategoryIdAsync(admin);
        var product = await CreateProductAsync(admin, Body(unitId, category, sku, "Item " + sku));
        return (admin, product, product.GetProperty("stockItemId").GetGuid());
    }

    /// <summary>A raw material's stock row of company A, held in lots (its master arrives with WB-1.4.3, so the row is written directly).</summary>
    protected async Task<Guid> RawMaterialAsync(HttpClient admin, Guid companyId)
    {
        var unitId = await UnitIdAsync(admin, 3);
        await using var db = Factory.CreateDbContext(companyId);
        var item = new StockItem { ItemType = StockItemType.RawMaterial, RefId = Guid.NewGuid(), UnitId = unitId, HoldingKind = HoldingKind.Lot };
        db.StockItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    protected static object Batch(decimal quantity, decimal unitCost = 10m, string expiry = "2030-12-31", string? number = null) =>
        new { number, quantity, unitCost, expiryDate = expiry };

    protected static Task<HttpResponseMessage> PostOpeningAsync(HttpClient client, Guid stockItemId, params object[] lines) =>
        PostAsync(client, Opening, new { stockItemId, lines });

    protected static Task<JsonElement> OpenAsync(HttpClient client, Guid stockItemId, params object[] lines) =>
        ExpectAsync(PostOpeningAsync(client, stockItemId, lines), HttpStatusCode.Created);

    protected static Task<HttpResponseMessage> AdjustAsync(HttpClient client, Guid stockItemId, string direction, decimal quantity, Guid? holdingId = null, object? newHolding = null, string reason = "Stock count") =>
        PostAsync(client, Adjustments, new { stockItemId, direction, quantity, reason, holdingId, newHolding });

    protected static Task<HttpResponseMessage> SendWithKeyAsync(HttpClient client, string url, object body, Guid key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return client.SendAsync(request);
    }

    protected static Task<JsonElement> ItemAsync(HttpClient client, Guid stockItemId, bool includeEmpty = false) =>
        ExpectAsync(client.GetAsync(ItemPath(stockItemId) + (includeEmpty ? "?includeEmpty=true" : string.Empty)), HttpStatusCode.OK);

    protected static async Task<decimal> OnHandAsync(HttpClient client, Guid stockItemId) => (await ItemAsync(client, stockItemId)).GetProperty("onHandQty").GetDecimal();

    /// <summary>The ledger invariants (REQ-024 #2): the item is the sum of its deltas and of its holdings; nothing is negative.</summary>
    protected async Task AssertLedgerAsync(Guid stockItemId)
    {
        var item = decimal.Parse(await ScalarAsync($"select on_hand_qty::text from stock_items where id = '{stockItemId}'"), System.Globalization.CultureInfo.InvariantCulture);
        var deltas = decimal.Parse(await ScalarAsync($"select coalesce(sum(qty_delta), 0)::text from stock_movements where stock_item_id = '{stockItemId}'"), System.Globalization.CultureInfo.InvariantCulture);
        var holdings = decimal.Parse(
            await ScalarAsync($"select (coalesce((select sum(qty_on_hand) from stock_batches where stock_item_id = '{stockItemId}'), 0) + coalesce((select sum(qty_on_hand) from inventory_lots where stock_item_id = '{stockItemId}'), 0))::text"),
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(item, deltas);
        Assert.Equal(item, holdings);
        Assert.True(item >= 0, $"On hand {item} is negative.");
        Assert.Equal("0", await ScalarAsync(
            $"""
            select count(*)::text from (
              select h.id from stock_batches h left join stock_movements m on m.stock_batch_id = h.id where h.stock_item_id = '{stockItemId}' group by h.id, h.qty_on_hand having h.qty_on_hand <> coalesce(sum(m.qty_delta), 0) or h.qty_on_hand < 0
              union all
              select h.id from inventory_lots h left join stock_movements m on m.inventory_lot_id = h.id where h.stock_item_id = '{stockItemId}' group by h.id, h.qty_on_hand having h.qty_on_hand <> coalesce(sum(m.qty_delta), 0) or h.qty_on_hand < 0) bad
            """));
    }

    /// <summary>A scope that acts as a user of company A outside HTTP, for postings run straight through the services.</summary>
    protected async Task InCompanyScopeAsync(Guid companyId, Guid userId, Func<IServiceProvider, Task> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RequestContext>();
        context.CompanyId = companyId;
        context.UserId = userId;
        context.RoleKind = Kalgee.Domain.Users.RoleKind.CompanyAdmin;
        await action(scope.ServiceProvider);
    }

    private static async Task<Guid> UnitIdAsync(HttpClient admin, int decimals)
    {
        var code = "u" + decimals;
        var existing = (await ItemsAsync(admin, "/v1/units?pageSize=100")).FirstOrDefault(u => Str(u, "code") == code);
        return existing.ValueKind == JsonValueKind.Undefined ? await UnitAsync(admin, code, decimals) : IdOf(existing);
    }

    private static async Task<Guid> CategoryIdAsync(HttpClient admin)
    {
        var existing = (await ItemsAsync(admin, "/v1/categories?pageSize=100")).FirstOrDefault(c => Str(c, "name") == "General");
        if (existing.ValueKind != JsonValueKind.Undefined)
        {
            return IdOf(existing);
        }

        await SetDefaultsAsync(admin, 6);
        return await CategoryAsync(admin);
    }
}
