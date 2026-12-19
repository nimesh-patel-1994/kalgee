using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>
/// Receipts from customers: part payment, the automatic receipt of a cash bill, advances and their allocation under the invoice locks
/// (TS-032 steps 1 to 4, SEC-BE-026, SEC-BE-027). Test data only.
/// </summary>
[Trait("Batch", "WB-2.2.3")]
public sealed class CustomerReceiptTests : SalesTestBase
{
    public CustomerReceiptTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>Stock at a price whose invoice comes to 5,000 (4,464.29 and 12 % tax) and one of 2,000 by rate.</summary>
    private Task<Goods> PricedGoodsAsync(HttpClient admin, string sku = "RC-1") =>
        GoodsAsync(admin, sku, Held("B1", 500, sellingPrice: 4464.29m, mrp: 10000));

    [Fact]
    [Trait("Scenario", "BE-T-211")]
    public async Task APartUpiPayment_LeavesTheRestOutstanding_OnTheInvoiceAndInTheLedger()
    {
        var admin = await AsAsync(AshaId);
        var goods = await PricedGoodsAsync(admin);
        var customer = IdOf(await CustomerAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        Assert.Equal((5000m, 5000m, 0m), (Dec(invoice, "grandTotal"), Dec(invoice, "outstanding"), Dec(invoice, "paidAmount")));

        var receipt = await ReceivedAsync(admin, customer, 2000, "upi", (IdOf(invoice), 2000));

        Assert.Equal(("RCT/2627/00001", 2000m, 2000m, 0m, "upi", "REF-1"), (
            Str(receipt, "number"), Dec(receipt, "amount"), Dec(receipt, "allocatedAmount"), Dec(receipt, "unallocatedAmount"), Str(receipt, "mode"), Str(receipt, "reference")));
        Assert.Equal((customer, "Sample Stores"), (receipt.GetProperty("customerId").GetGuid(), Str(receipt, "customerName")));
        var allocation = receipt.GetProperty("allocations")[0];
        Assert.Equal((Str(invoice, "number"), 2000m), (Str(allocation, "salesInvoiceNumber"), Dec(allocation, "amount")));

        var read = await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}");
        Assert.Equal((3000m, 2000m), (Dec(read, "outstanding"), Dec(read, "paidAmount")));
        var onInvoice = read.GetProperty("receipts")[0];
        Assert.Equal((IdOf(receipt), "upi", 2000m), (onInvoice.GetProperty("customerReceiptId").GetGuid(), Str(onInvoice, "mode"), Dec(onInvoice, "amount")));

        var ledger = await GetAsync(admin, $"{Customers}/{customer}/ledger");
        Assert.Equal((0m, 3000m), (Dec(ledger, "openingBalance"), Dec(ledger, "closingBalance")));
        Assert.Equal([("invoice", 5000m, 0m, 5000m, null), ("receipt", 0m, 2000m, 3000m, "upi")], ledger.GetProperty("items").EnumerateArray()
            .Select(i => (Str(i, "documentType")!, Dec(i, "debit"), Dec(i, "credit"), Dec(i, "balance"), i.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String ? mode.GetString() : null)));
        Assert.Equal(3000m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        Assert.Equal(3000m, Dec(Assert.Single(await ItemsAsync(admin, $"{Invoices}?status=open")), "outstanding"));
        Assert.Empty(await ItemsAsync(admin, $"{Invoices}?status=paid"));
        Assert.Equal(3000m, Dec(Assert.Single(await ItemsAsync(admin, $"{Invoices}?customerId={customer}")), "outstanding"));

        // Paying the rest closes the invoice.
        await ReceivedAsync(admin, customer, 3000, "cash", (IdOf(invoice), 3000));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"), "outstanding"));
        Assert.Empty(await ItemsAsync(admin, $"{Invoices}?status=open"));
        Assert.Single(await ItemsAsync(admin, $"{Invoices}?status=paid"));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        Assert.Equal(2, (await ItemsAsync(admin, $"{Receipts}?customerId={customer}")).Count);
        Assert.Equal(2, (await ItemsAsync(admin, $"{Receipts}?salesInvoiceId={IdOf(invoice)}")).Count);
        Assert.Equal(IdOf(receipt), IdOf(await GetAsync(admin, $"{Receipts}/{IdOf(receipt)}")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-212")]
    public async Task ACashBill_RecordsItsReceiptAutomatically_AndOtherBillsDoNot()
    {
        var admin = await AsAsync(AshaId);
        var goods = await PricedGoodsAsync(admin);

        var card = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "payment", new { mode = "card", reference = "TXN-1" }));
        var receipt = Assert.Single(await ItemsAsync(admin, Receipts));
        Assert.Equal(("RCT/2627/00001", Dec(card, "grandTotal"), "card", "TXN-1", IdOf(card)), (
            Str(receipt, "number"), Dec(receipt, "amount"), Str(receipt, "mode"), Str(receipt, "reference"), receipt.GetProperty("salesInvoiceId").GetGuid()));
        Assert.Equal(JsonValueKind.Null, receipt.GetProperty("customerId").ValueKind);
        Assert.Equal((Dec(card, "grandTotal"), 0m), (Dec(receipt, "allocatedAmount"), Dec(receipt, "unallocatedAmount")));
        Assert.Equal((0m, Dec(card, "grandTotal"), "card"), (
            Dec(card, "outstanding"), Dec(card, "paidAmount"), Str(card.GetProperty("receipts")[0], "mode")));
        Assert.Equal(IdOf(card), IdOf(Assert.Single(await ItemsAsync(admin, $"{Invoices}?status=paid"))));
        Assert.Empty(await ItemsAsync(admin, $"{Invoices}?status=open"));

        var plain = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Equal(("RCT/2627/00002", "cash"), (
            Str((await ItemsAsync(admin, Receipts))[0], "number"), Str((await ItemsAsync(admin, Receipts))[0], "mode")));
        Assert.Equal(0m, Dec(plain, "outstanding"));

        // A credit bill takes no payment; the refusal uses no number.
        var customer = IdOf(await CustomerAsync(admin, "Terms Stores", termsDays: 15));
        await RefusedAsync(CreateInvoice(admin, With(CreditBill(customer, Line(goods.ProductId, 1)), "payment", new { mode = "cash" })), 400, "payment-not-allowed");
        using (var bitcoin = await CreateInvoice(admin, With(Bill(Line(goods.ProductId, 1)), "payment", new { mode = "bitcoin" })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bitcoin.StatusCode);
        }

        Assert.Equal(2, await CountAsync("customer_receipts"));
        var credit = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        Assert.Equal("INV/2627/00003", Str(credit, "number"));
        Assert.Equal(DateOnly.Parse(Today, System.Globalization.CultureInfo.InvariantCulture).AddDays(15).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Str(credit, "dueDate"));
        Assert.Equal((Dec(credit, "grandTotal"), 0m), (Dec(credit, "outstanding"), Dec(credit, "paidAmount")));
        Assert.Equal(2, await CountAsync("customer_receipts"));

        // A cash bill of a customer: the receipt is theirs and their balance stays 0.
        var cashOfCustomer = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "customerId", customer));
        Assert.Equal(customer, (await ItemsAsync(admin, $"{Receipts}?customerId={customer}")).Single().GetProperty("customerId").GetGuid());
        Assert.Equal(Dec(credit, "grandTotal"), Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));

        // Cancelling the cash bill the same day takes its receipt with it: the receipt reads void, the others stay active.
        var cashReceipt = (await ItemsAsync(admin, $"{Receipts}?customerId={customer}")).Single();
        Assert.Equal("active", Str(cashReceipt, "status"));
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(cashOfCustomer)}/cancel", new { reason = "Wrong buyer", version = VersionOf(cashOfCustomer) }, Guid.NewGuid()),
            HttpStatusCode.OK);
        var cancelled = await GetAsync(admin, $"{Invoices}/{IdOf(cashOfCustomer)}");
        Assert.Equal("void", Str(await GetAsync(admin, $"{Receipts}/{cashReceipt.GetProperty("id").GetGuid()}"), "status"));
        Assert.Equal("void", Str((await ItemsAsync(admin, $"{Receipts}?customerId={customer}")).Single(), "status"));
        Assert.Equal((0m, 0m, 0), (Dec(cancelled, "outstanding"), Dec(cancelled, "paidAmount"), cancelled.GetProperty("receipts").GetArrayLength()));
        Assert.Equal(Dec(credit, "grandTotal"), Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        var rows = (await GetAsync(admin, $"{Customers}/{customer}/ledger")).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            [("invoice", 0m, 0m, "cancelled"), ("receipt", 0m, 0m, "cancelled")],
            rows.Where(r => r.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String).Select(r => (Str(r, "documentType")!, Dec(r, "debit"), Dec(r, "credit"), Str(r, "status")!)));
        Assert.Equal(Dec(credit, "grandTotal"), Dec(rows[^1], "balance"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-213")]
    public async Task AnAdvance_IsSetAgainstALaterInvoice_AndTheRulesOfAnAllocationHold()
    {
        var admin = await AsAsync(AshaId);
        var goods = await PricedGoodsAsync(admin);
        var customer = IdOf(await CustomerAsync(admin));
        var other = IdOf(await CustomerAsync(admin, "Other Stores"));

        var advance = await ReceivedAsync(admin, customer, 3000, "bank");
        Assert.Equal((0m, 3000m, 0), (Dec(advance, "allocatedAmount"), Dec(advance, "unallocatedAmount"), advance.GetProperty("allocations").GetArrayLength()));
        Assert.Equal(-3000m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        Assert.Single(await ItemsAsync(admin, $"{Receipts}?unallocatedOnly=true"));

        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 1785.71m)));
        Assert.Equal(2000m, Dec(invoice, "grandTotal"));
        var settled = await ExpectAsync(SettleAsync(admin, advance, (IdOf(invoice), 2000)), HttpStatusCode.OK);
        Assert.Equal((2000m, 1000m, 1), (Dec(settled, "allocatedAmount"), Dec(settled, "unallocatedAmount"), settled.GetProperty("allocations").GetArrayLength()));
        var read = await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}");
        Assert.Equal((0m, 2000m), (Dec(read, "outstanding"), Dec(read, "paidAmount")));
        Assert.Equal(-1000m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));

        // Nothing is left on the invoice.
        var over = await RefusedAsync(SettleAsync(admin, advance, (IdOf(invoice), 500)), 422, "allocation-exceeds-outstanding");
        Assert.Equal(0m, Dec(over, "outstanding"));
        Assert.Equal(1000m, Dec(await GetAsync(admin, $"{Receipts}/{IdOf(advance)}"), "unallocatedAmount"));

        // More than the receipt still holds, another customer's invoice, a cancelled one.
        var open = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        var tooMuch = await RefusedAsync(SettleAsync(admin, advance, (IdOf(open), 1500)), 422, "allocation-exceeds-receipt");
        Assert.Equal(1000m, Dec(tooMuch, "unallocated"));
        var foreign = await InvoicedAsync(admin, CreditBill(other, Line(goods.ProductId, 1)));
        await RefusedAsync(SettleAsync(admin, advance, (IdOf(foreign), 100)), 422, "allocation-customer-mismatch");
        await RefusedAsync(ReceiveAsync(admin, customer, 500, "cash", (IdOf(foreign), 100)), 422, "allocation-customer-mismatch");
        var voided = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(voided)}/cancel", new { reason = "Wrong item", version = VersionOf(voided) }, Guid.NewGuid()),
            HttpStatusCode.OK);
        await RefusedAsync(SettleAsync(admin, advance, (IdOf(voided), 100)), 422, "invoice-cancelled");
        await RefusedAsync(ReceiveAsync(admin, customer, 500, "cash", (IdOf(open), 100), (IdOf(foreign), 100)), 422, "allocation-customer-mismatch");
        await RefusedAsync(ReceiveAsync(admin, customer, 50, "cash", (IdOf(open), 100)), 422, "allocation-exceeds-receipt");
        await RefusedAsync(ReceiveAsync(admin, customer, 500, "cash", (IdOf(open), 5001)), 422, "allocation-exceeds-outstanding");
        await ExpectProblemAsync(ReceiveAsync(admin, customer, 500, "cash", (Guid.NewGuid(), 100)), 404, "not-found");
        Assert.Equal(1, await CountAsync("customer_receipts"));
        Assert.Equal("2000.00", await ScalarAsync($"select allocated_amount::text from customer_receipts where id = '{IdOf(advance)}'"));

        // The allocation rows cannot be changed or removed by the application.
        foreach (var sql in new[] { "update receipt_allocations set amount = 1", "delete from receipt_allocations" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync(sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        // An invoice with a receipt against it is not cancelled; the receipt stays.
        var paid = await ReceivedAsync(admin, customer, 100, "cash", (IdOf(open), 100));
        var refusal = await RefusedAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(open)}/cancel", new { reason = "Changed my mind", version = VersionOf(open) }, Guid.NewGuid()), 422, "invoice-not-cancellable");
        Assert.Contains("receipt", refusal.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("issued", Str(await GetAsync(admin, $"{Invoices}/{IdOf(open)}"), "status"));
        Assert.Equal(IdOf(paid), IdOf(await GetAsync(admin, $"{Receipts}/{IdOf(paid)}")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-213")]
    public async Task TwoReceiptsForTheLastOfAnInvoice_GiveExactlyOne_AndTwoAllocationsOfOneReceiptToo()
    {
        var admin = await AsAsync(AshaId);
        var goods = await PricedGoodsAsync(admin);
        var customer = IdOf(await CustomerAsync(admin));
        for (var i = 0; i < 10; i++)
        {
            var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1, rate: 1785.71m)));
            await ReceivedAsync(admin, customer, 1000, "upi", (IdOf(invoice), 1000));

            var responses = await TogetherAsync(_ => ReceiveAsync(admin, customer, 1000, "upi", (IdOf(invoice), 1000)));
            var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
            var refused = JsonElement.Parse(await responses.Single(r => r.StatusCode != HttpStatusCode.Created).Content.ReadAsStringAsync());
            foreach (var response in responses)
            {
                response.Dispose();
            }

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], statuses);
            Assert.Equal("allocation-exceeds-outstanding", Str(refused, "code"));
            Assert.Equal("2000.00 2", await ScalarAsync(
                $"select sum(amount)::text || ' ' || count(*)::text from receipt_allocations where sales_invoice_id = '{IdOf(invoice)}'"));
            Assert.Equal(0m, Dec(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"), "outstanding"));
        }

        // One receipt of 5,000 and two invoices of 5,000: its two allocations of 3,000 cannot both be made.
        var first = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        var second = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        var advance = await ReceivedAsync(admin, customer, 5000, "bank");
        var results = await TogetherAsync(n => SettleAsync(admin, advance, (IdOf(n == 0 ? first : second), 3000)));
        var codes = results.Select(r => r.StatusCode).Order().ToArray();
        foreach (var response in results)
        {
            response.Dispose();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity], codes);
        Assert.Equal("3000.00", await ScalarAsync($"select allocated_amount::text from customer_receipts where id = '{IdOf(advance)}'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-213")]
    public async Task AReceiptIsCheckedAndSavedOnce_AndStaffNeedTheirOwnPermissions()
    {
        var admin = await AsAsync(AshaId);
        var goods = await PricedGoodsAsync(admin);
        var customer = IdOf(await CustomerAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));

        var key = Guid.NewGuid();
        var body = new { customerId = customer, amount = 700, mode = "cash", note = "Part payment", allocations = new[] { new { salesInvoiceId = IdOf(invoice), amount = 700 } } };
        var first = await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, Receipts, body, key), HttpStatusCode.Created);
        Assert.Equal((IdOf(first), Str(first, "number")), (IdOf(replay), Str(replay, "number")));
        Assert.Equal((1, 1), (await CountAsync("customer_receipts"), await CountAsync("receipt_allocations")));
        await ExpectProblemAsync(SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5, mode = "cash" }, key), 422, "idempotency-key-reused");
        using (var noKey = await admin.PostAsJsonAsync(Receipts, body))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        }

        using (var bitcoin = await SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5, mode = "bitcoin" }, Guid.NewGuid()))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bitcoin.StatusCode);
        }

        await ExpectInvalidAsync(SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 0, mode = "cash" }, Guid.NewGuid()), "amount");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5.005m, mode = "cash" }, Guid.NewGuid()), "amount");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5, mode = "cash", receivedOn = "2099-01-01" }, Guid.NewGuid()), "receivedOn");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5, mode = "cash", reference = new string('R', 41) }, Guid.NewGuid()), "reference");
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, Receipts, new { customerId = customer, amount = 5, mode = "cash", allocations = new[] { new { salesInvoiceId = IdOf(invoice), amount = 1 }, new { salesInvoiceId = IdOf(invoice), amount = 1 } } }, Guid.NewGuid()),
            "allocations");
        await ExpectProblemAsync(SendWithKeyAsync(admin, Receipts, new { customerId = Guid.NewGuid(), amount = 5, mode = "cash" }, Guid.NewGuid()), 404, "not-found");
        await ExpectInvalidAsync(SettleAsync(admin, first), "allocations");
        await ExpectProblemAsync(
            SendWithKeyAsync(admin, $"{Receipts}/{Guid.NewGuid()}/allocations", new { allocations = new[] { new { salesInvoiceId = IdOf(invoice), amount = 1 } } }, Guid.NewGuid()), 404, "not-found");
        Assert.Equal("true", await ScalarAsync($"select (count(*) > 0)::text from audit_log where entity_type = 'customerReceipt' and entity_id = '{IdOf(first)}'"));

        // The receipt of a walk-in cash bill has no customer, so nothing more can be set against it.
        var cash = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        var automatic = (await ItemsAsync(admin, $"{Receipts}?salesInvoiceId={IdOf(cash)}")).Single();
        await RefusedAsync(SettleAsync(admin, automatic, (IdOf(invoice), 1)), 422, "allocation-customer-mismatch");

        await ExpectAsync(
            admin.PutAsJsonAsync($"{Customers}/{customer}", new { name = "Sample Stores", stateCode = "24", active = false, version = VersionOf(await GetAsync(admin, $"{Customers}/{customer}")) }),
            HttpStatusCode.OK);
        await RefusedAsync(ReceiveAsync(admin, customer, 5), 422, "customer-inactive");

        var viewer = await StaffWithAsync("customer_receipts:view");
        await ExpectAsync(viewer.GetAsync($"{Receipts}/{IdOf(first)}"), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync(Receipts), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync($"{Customers}/{customer}/ledger"), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync("/v1/receivables/ageing"), HttpStatusCode.OK);
        foreach (var refused in new[] { await ReceiveAsync(viewer, customer, 5), await SettleAsync(viewer, first, (IdOf(invoice), 1)) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }

        var sales = await StaffWithAsync("sales_invoices:view", "sales_invoices:create", "sales_invoices:edit");
        foreach (var refused in new[] { await sales.GetAsync(Receipts), await sales.GetAsync($"{Receipts}/{IdOf(first)}"), await sales.GetAsync($"{Customers}/{customer}/ledger"), await sales.GetAsync("/v1/receivables/ageing") })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }

        var stranger = await AsAsync(ChitraId);
        await ExpectProblemAsync(stranger.GetAsync($"{Receipts}/{IdOf(first)}"), 404, "not-found");
        await ExpectProblemAsync(ReceiveAsync(stranger, customer, 5), 404, "not-found");
        await ExpectProblemAsync(SettleAsync(stranger, first, (IdOf(invoice), 1)), 404, "not-found");
        Assert.Empty(await ItemsAsync(stranger, Receipts));
    }
}
