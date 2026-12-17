using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>Customers, walk-in rules, sellable products, reads, cancel, tenancy and permissions (WB-2.2.1).</summary>
[Trait("Batch", "WB-2.2.1")]
public sealed class CustomerAndReadTests : SalesTestBase
{
    public CustomerAndReadTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-202")]
    public async Task Customers_TakeTheStateOfTheirGstin_AndAreListedAndEdited()
    {
        var admin = await AsAsync(AshaId);

        var made = await ExpectAsync(
            admin.PostAsJsonAsync(Customers, new
            {
                name = " Zed Stores ",
                mobile = "9876543210",
                gstin = Gstin("27"),
                billingAddress = new { line1 = "1 Sample Lane", city = "Test City", pincode = "400001" },
            }),
            HttpStatusCode.Created);
        await CustomerAsync(admin, "Able Traders");

        Assert.Equal(("Zed Stores", "27", "+919876543210", "retail"), (
            made.GetProperty("name").GetString(), made.GetProperty("stateCode").GetString(), made.GetProperty("mobile").GetString(), made.GetProperty("customerType").GetString()));
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Customers, new { name = "Bad", gstin = Gstin("27")[..14] + (Gstin("27")[14] == 'A' ? 'B' : 'A') }), "gstin");
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Customers, new { name = "Bad", gstin = Gstin("27"), stateCode = "24" }), "stateCode");
        await ExpectInvalidAsync(admin.PostAsJsonAsync(Customers, new { name = "Bad" }), "stateCode");

        var names = (await ItemsAsync(admin, Customers)).Select(c => c.GetProperty("name").GetString());
        Assert.Equal(["Able Traders", "Zed Stores"], names);
        Assert.Single(await ItemsAsync(admin, Customers + "?q=98765"));

        var id = IdOf(made);
        var edited = await ExpectAsync(
            admin.PutAsJsonAsync($"{Customers}/{id}", new { name = "Zed Stores", stateCode = "24", customerType = "wholesale", paymentTermsDays = 15, active = false, version = VersionOf(made) }),
            HttpStatusCode.OK);
        Assert.False(edited.GetProperty("active").GetBoolean());
        await RefusedAsync(
            admin.PutAsJsonAsync($"{Customers}/{id}", new { name = "Zed", stateCode = "24", active = true, version = VersionOf(made) }), 409, "conflict-version");
        Assert.Single(await ItemsAsync(admin, Customers));
        Assert.Single(await ItemsAsync(admin, Customers + "?active=false&customerType=wholesale"));
        Assert.Equal("24", (await GetAsync(admin, $"{Customers}/{id}")).GetProperty("stateCode").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-T-202")]
    public async Task WalkInInactiveAndWholesaleRules()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "W-1");

        await RefusedAsync(CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "billType", "credit")), 422, "customer-required");
        var walkIn = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Equal(("Cash customer", "b2c"), (walkIn.GetProperty("buyerName").GetString(), walkIn.GetProperty("invoiceType").GetString()));
        var named = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "walkIn", new { name = "Sample Buyer", mobile = "9876500000" }));
        Assert.Equal("+919876500000", named.GetProperty("buyer").GetProperty("mobile").GetString());

        var customer = await CustomerAsync(admin, "Terms Stores", termsDays: 10);
        var credit = With(With(Bill(Line(goods.ProductId, 1)), "billType", "credit"), "customerId", IdOf(customer));
        var invoice = await InvoicedAsync(admin, credit);
        Assert.Equal(DateOnly.Parse(Today, System.Globalization.CultureInfo.InvariantCulture).AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), invoice.GetProperty("dueDate").GetString());
        await RefusedAsync(CreateInvoice(admin, With(credit, "payment", new { mode = "upi" })), 400, "payment-not-allowed");

        await Factory.ExecuteAsOwnerAsync($"update products set wholesale_price = 75 where id = '{goods.ProductId}'");
        var wholesale = await InvoicedAsync(admin, With(credit, "billType", "wholesale"));
        Assert.Equal(75m, Dec(Lines(wholesale)[0], "rate"));

        await ExpectAsync(
            admin.PutAsJsonAsync($"{Customers}/{IdOf(customer)}", new { name = "Terms Stores", stateCode = "24", active = false, version = VersionOf(customer) }),
            HttpStatusCode.OK);
        await RefusedAsync(CreateInvoice(admin, credit), 422, "customer-inactive");

        await Factory.ExecuteAsOwnerAsync($"update products set active = false where id = '{goods.ProductId}'");
        await RefusedAsync(CreateInvoice(admin, Bill(Line(goods.ProductId, 1))), 422, "product-not-sellable");
    }

    [Fact]
    [Trait("Scenario", "BE-T-202")]
    public async Task SellableProducts_ForASalesRole_ShowTheFirstBatchThatHasNotExpired()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "Q-1", Held("OLD", 3, "2026-01-01"), Held("LATER", 4, "2027-06-30"), Held("SOON", 5, "2027-03-31", sellingPrice: 88));
        await Factory.ExecuteAsOwnerAsync($"update products set barcode = '8900000000012' where id = '{goods.ProductId}'");
        var seller = await StaffWithAsync("sales_invoices:create");

        var product = Assert.Single(await ItemsAsync(seller, Sellable + "?q=8900000000012"));

        Assert.Equal((goods.ProductId, 9m), (product.GetProperty("productId").GetGuid(), Dec(product, "sellableQty")));
        var first = product.GetProperty("firstBatch");
        Assert.Equal(("SOON", 88m), (first.GetProperty("batchNumber").GetString(), Dec(first, "sellingPrice")));
        Assert.Single(await ItemsAsync(seller, Sellable + "?q=q-1"));
        Assert.Empty(await ItemsAsync(seller, Sellable + "?q=890000000001"));
        using var tooMany = await seller.GetAsync(Sellable + "?pageSize=26");
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);

        // The role has no stock:view and still picks a batch: FEFO order, the expired one left out, no cost.
        var url = $"{Sellable}/{goods.StockItemId}/batches";
        var batches = await ItemsAsync(seller, url);
        Assert.Equal(["SOON", "LATER"], batches.Select(b => b.GetProperty("batchNumber").GetString()!));
        Assert.Equal(
            ["batchId", "batchNumber", "expiryDate", "mrp", "quantity", "sellingPrice"],
            batches[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("LATER", Assert.Single(await ItemsAsync(seller, url + "?page=2&pageSize=1")).GetProperty("batchNumber").GetString());
        await RefusedAsync(seller.GetAsync($"/v1/stock/items/{goods.StockItemId}"), 403, "forbidden");
        var other = await AsAsync(ChitraId);
        await RefusedAsync(other.GetAsync(url), 404, "not-found");
        await RefusedAsync((await StaffWithAsync("sales_invoices:view")).GetAsync(url), 403, "forbidden");
        await Factory.ExecuteAsOwnerAsync($"update products set active = false where id = '{goods.ProductId}'");
        await RefusedAsync(seller.GetAsync(url), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-203")]
    public async Task Cancel_OnTheInvoiceDate_ReturnsTheStockToTheSameBatches()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "X-1", Held("A", 2, "2027-01-10"), Held("B", 5, "2027-01-20"));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 4)));
        var cancel = $"{Invoices}/{IdOf(invoice)}/cancel";
        var body = new { reason = "Wrong item billed", version = VersionOf(invoice) };

        await RefusedAsync(SendWithKeyAsync(admin, cancel, new { reason = "Stale", version = VersionOf(invoice) + 1 }, Guid.NewGuid()), 409, "conflict-version");
        var key = Guid.NewGuid();
        var cancelled = await ExpectAsync(SendWithKeyAsync(admin, cancel, body, key), HttpStatusCode.OK);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, cancel, body, key), HttpStatusCode.OK);
        await RefusedAsync(SendWithKeyAsync(admin, cancel, body, Guid.NewGuid()), 422, "invoice-not-cancellable");

        Assert.Equal(("cancelled", "Wrong item billed", invoice.GetProperty("number").GetString()), (
            cancelled.GetProperty("status").GetString(), cancelled.GetProperty("cancelReason").GetString(), cancelled.GetProperty("number").GetString()));
        Assert.Equal(IdOf(cancelled), IdOf(replay));
        var holdings = (await ItemAsync(admin, goods.StockItemId)).GetProperty("holdings").EnumerateArray()
            .ToDictionary(h => h.GetProperty("number").GetString()!, h => h.GetProperty("quantity").GetDecimal());
        Assert.Equal((2m, 5m), (holdings["A"], holdings["B"]));
        Assert.Equal(2, await CountAsync("stock_movements where movement_source = 'return' and source_type = 'sales-invoice-cancel'"));
        await AssertLedgerAsync(goods.StockItemId);

        var next = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Equal("INV/2627/00002", next.GetProperty("number").GetString());
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(1);
        var later = await AsAsync(AshaId);
        await RefusedAsync(
            SendWithKeyAsync(later, $"{Invoices}/{IdOf(next)}/cancel", new { reason = "Too late", version = VersionOf(next) }, Guid.NewGuid()),
            422,
            "invoice-not-cancellable");
    }

    [Fact]
    [Trait("Scenario", "BE-T-203")]
    public async Task List_FiltersSortsAndSearches()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "L-1");
        var customer = IdOf(await CustomerAsync(admin, "Listed Stores", gstin: Gstin("24")));
        var cash = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        var credit = await InvoicedAsync(admin, With(With(Bill(Line(goods.ProductId, 3)), "billType", "credit"), "customerId", customer));
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(cash)}/cancel", new { reason = "Test cancel", version = VersionOf(cash) }, Guid.NewGuid()),
            HttpStatusCode.OK);

        async Task<Guid[]> Ids(string query) => [.. (await ItemsAsync(admin, Invoices + query)).Select(IdOf)];

        Assert.Equal([IdOf(credit), IdOf(cash)], await Ids(string.Empty));
        Assert.Equal([IdOf(cash), IdOf(credit)], await Ids("?sort=invoiceDate"));
        Assert.Equal([IdOf(credit), IdOf(cash)], await Ids("?sort=-grandTotal"));
        Assert.Equal([IdOf(credit)], await Ids("?billType=credit"));
        Assert.Equal([IdOf(credit)], await Ids("?invoiceType=b2b"));
        Assert.Equal([IdOf(cash)], await Ids("?status=cancelled"));
        Assert.Equal([IdOf(credit)], await Ids("?status=open"));
        Assert.Empty(await Ids("?status=paid"));
        Assert.Equal([IdOf(credit)], await Ids($"?customerId={customer}"));
        Assert.Equal([IdOf(credit)], await Ids("?q=listed"));
        Assert.Equal([IdOf(cash)], await Ids("?q=00001"));
        Assert.Equal(2, (await Ids($"?fromDate={Today}&toDate={Today}")).Length);
        Assert.Empty(await Ids("?toDate=2026-01-01"));
        using var bad = await admin.GetAsync(Invoices + "?status=nope");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-203")]
    public async Task AnotherCompanyFindsNothing_AndEachRouteNeedsItsPermission()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "P-1");
        var customer = IdOf(await CustomerAsync(admin));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        var id = IdOf(invoice);
        var other = await AsAsync(ChitraId);
        var theirs = new[]
        {
            Bill(Line(goods.ProductId, 1)),
            With(Bill(Line(goods.ProductId, 1, goods.Batches["B1"])), "customerId", customer),
        };

        await RefusedAsync(other.GetAsync($"{Invoices}/{id}"), 404, "not-found");
        await RefusedAsync(other.GetAsync($"{Customers}/{customer}"), 404, "not-found");
        await RefusedAsync(SendWithKeyAsync(other, $"{Invoices}/{id}/cancel", new { reason = "Not mine", version = 0 }, Guid.NewGuid()), 404, "not-found");
        foreach (var body in theirs)
        {
            await RefusedAsync(CreateInvoice(other, body), 404, "not-found");
            await RefusedAsync(other.PostAsJsonAsync(Preview, body), 404, "not-found");
        }

        Assert.Empty(await ItemsAsync(other, Invoices));
        Assert.Empty(await ItemsAsync(other, Customers));
        Assert.Empty(await ItemsAsync(other, Sellable));

        var viewer = await StaffWithAsync("sales_invoices:view", "customers:view");
        await GetAsync(viewer, $"{Invoices}/{id}");
        await RefusedAsync(CreateInvoice(viewer, Bill(Line(goods.ProductId, 1))), 403, "forbidden");
        await RefusedAsync(viewer.PostAsJsonAsync(Preview, Bill(Line(goods.ProductId, 1))), 403, "forbidden");
        await RefusedAsync(viewer.GetAsync(Sellable), 403, "forbidden");
        await RefusedAsync(SendWithKeyAsync(viewer, $"{Invoices}/{id}/cancel", new { reason = "No right", version = VersionOf(invoice) }, Guid.NewGuid()), 403, "forbidden");
        await RefusedAsync(viewer.PostAsJsonAsync(Customers, new { name = "No Right", stateCode = "24" }), 403, "forbidden");
        var nobody = await StaffWithAsync("products:view");
        await RefusedAsync(nobody.GetAsync(Invoices), 403, "forbidden");
        await RefusedAsync(nobody.GetAsync(Customers), 403, "forbidden");
    }
}
