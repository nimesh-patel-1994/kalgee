using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>
/// Credit notes (sales returns): stock back to the same batch, tax reversed at the invoice's rates, B2B or B2C inherited, the customer's
/// balance reduced, the races of two returns and the printed note (TS-033 step 1, SEC-BE-026, SEC-BE-027). Test data only.
/// </summary>
[Trait("Batch", "WB-2.2.4")]
public sealed class CreditNoteTests : ReturnsTestBase
{
    public CreditNoteTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task ACreditNote_OfAB2BInvoice_IsB2B_PutsStockBackInTheSameBatch_AndReversesTheTaxAtTheInvoiceRates()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-1", Held("B1", 50), Held("B2", 50, expiry: "2031-12-31"));
        var customer = IdOf(await BusinessAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10, goods.Batches["B1"])));
        Assert.Equal((1000m, 60m, 60m, 0m, 1120m), Totals(invoice));
        Assert.Equal(40m, await BatchQuantityAsync(goods.Batches["B1"]));

        var note = await ReturnedAsync(admin, invoice, 2);

        Assert.Equal(("CN/2627/00001", "b2b", "intra-state", Str(invoice, "number")), (Str(note, "number"), Str(note, "invoiceType"), Str(note, "supplyType"), Str(note, "salesInvoiceNumber")));
        Assert.Equal((200m, 12m, 12m, 0m, 224m, 0m), (Dec(note, "taxableTotal"), Dec(note, "cgstTotal"), Dec(note, "sgstTotal"), Dec(note, "igstTotal"), Dec(note, "grandTotal"), Dec(note, "roundOff")));
        Assert.Equal(customer, note.GetProperty("customerId").GetGuid());
        var line = note.GetProperty("lines")[0];
        Assert.Equal((LineIdOf(invoice), "B1", 2m, true, 200m), (line.GetProperty("salesInvoiceLineId").GetGuid(), Str(line, "batchNumber"), Dec(line, "quantity"), line.GetProperty("restocked").GetBoolean(), Dec(line, "taxable")));
        Assert.Equal((6m, 6m, 0m, 12m, 12m), (Dec(line.GetProperty("tax"), "cgstRate"), Dec(line.GetProperty("tax"), "sgstRate"), Dec(line.GetProperty("tax"), "igstRate"), Dec(line.GetProperty("tax"), "cgstAmount"), Dec(line.GetProperty("tax"), "sgstAmount")));

        // The same batch, not the other one, with a "return" movement of the credit note (REQ-045 AC 1).
        Assert.Equal(42m, await BatchQuantityAsync(goods.Batches["B1"]));
        Assert.Equal(50m, await BatchQuantityAsync(goods.Batches["B2"]));
        Assert.Equal(1, await CountAsync($"stock_movements where source_type = 'credit-note' and source_id = '{IdOf(note)}' and stock_batch_id = '{goods.Batches["B1"]}' and qty_delta = 2 and movement_source = 'return'"));
        await AssertLedgerAsync(goods.StockItemId);

        var read = await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}");
        Assert.Equal((2m, 224m, 896m), (Dec(Lines(read)[0], "returnedQty"), Dec(read, "creditNoteTotal"), Dec(read, "outstanding")));
        var reference = Assert.Single(read.GetProperty("creditNotes").EnumerateArray());
        Assert.Equal((IdOf(note), "CN/2627/00001", 224m), (reference.GetProperty("creditNoteId").GetGuid(), Str(reference, "number"), Dec(reference, "grandTotal")));
        Assert.Equal(896m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        Assert.Equal(896m, Dec(Assert.Single(await ItemsAsync(admin, $"{Invoices}?status=open")), "outstanding"));
        Assert.Equal(IdOf(note), IdOf(await GetAsync(admin, $"{CreditNotes}/{IdOf(note)}")));
        Assert.Equal(IdOf(note), IdOf(Assert.Single(await ItemsAsync(admin, $"{CreditNotes}?salesInvoiceId={IdOf(invoice)}&invoiceType=b2b&customerId={customer}"))));
        Assert.Empty(await ItemsAsync(admin, $"{CreditNotes}?invoiceType=b2c"));

        // The ledger lists the note as a credit and the balance follows.
        var ledger = await GetAsync(admin, $"{Customers}/{customer}/ledger");
        Assert.Equal(896m, Dec(ledger, "closingBalance"));
        Assert.Equal([("invoice", 1120m, 0m, 1120m), ("credit-note", 0m, 224m, 896m)], ledger.GetProperty("items").EnumerateArray()
            .Select(i => (Str(i, "documentType")!, Dec(i, "debit"), Dec(i, "credit"), Dec(i, "balance"))));
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task ACreditNote_OfAB2CBill_IsB2C_AndDamagedGoodsAreNotPutBackInStock()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-2", Held("B1", 20));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 4)));
        Assert.Equal("b2c", Str(invoice, "invoiceType"));

        var note = await ReturnedAsync(admin, invoice, 1, restock: false);

        Assert.Equal(("b2c", 112m, false), (Str(note, "invoiceType"), Dec(note, "grandTotal"), note.GetProperty("lines")[0].GetProperty("restocked").GetBoolean()));
        Assert.Equal(16m, await BatchQuantityAsync(goods.Batches["B1"]));
        Assert.Equal(0, await MovementsAsync("credit-note", IdOf(note)));
        // Damaged goods are returned all the same: they cannot be returned again.
        Assert.Equal(1m, Dec(Lines(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"))[0], "returnedQty"));
        await RefusedAsync(ReturnAsync(admin, invoice, 4), 422, "return-exceeds-sold");
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task AReturnAboveWhatWasSoldLessWhatCameBack_IsRefused_AndNothingChanges()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-3", Held("B1", 30));
        var customer = IdOf(await BusinessAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10)));
        await ReturnedAsync(admin, invoice, 3);

        var refused = await RefusedAsync(ReturnAsync(admin, invoice, 8), 422, "return-exceeds-sold");

        Assert.Equal((0, 7m, 8m), (refused.GetProperty("lineIndex").GetInt32(), Dec(refused, "returnable"), Dec(refused, "requested")));
        Assert.Equal(1, await CountAsync("credit_notes"));
        Assert.Equal(3m, Dec(Lines(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"))[0], "returnedQty"));
        Assert.Equal(23m, await OnHandAsync(admin, goods.StockItemId));
        // A whole return of what is left is fine, and the line is then closed.
        await ReturnedAsync(admin, invoice, 7);
        await RefusedAsync(ReturnAsync(admin, invoice, 1), 422, "return-exceeds-sold");
        // Quantities outside the unit and lines of another invoice are refused as input.
        await ExpectInvalidAsync(ReturnAsync(admin, invoice, 1.5m), "lines[0].quantity");
        var other = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 1)));
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, CreditNotes, new { salesInvoiceId = IdOf(other), reason = "Wrong line", lines = new[] { new { salesInvoiceLineId = LineIdOf(invoice), quantity = 1 } } }, Guid.NewGuid()),
            "lines");
        await ExpectInvalidAsync(ReturnAsync(admin, other, 1, reason: "no"), "reason");
        await ExpectInvalidAsync(ReturnAsync(admin, other, 1, noteDate: "2026-11-14"), "noteDate");
        await ExpectInvalidAsync(ReturnAsync(admin, other, 1, noteDate: "2026-11-16"), "noteDate");
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task AReturnOnAPaidInvoice_IsCustomerCredit_AndACancelledInvoiceTakesNoReturn()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-4", Held("B1", 30));
        var customer = IdOf(await BusinessAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10)));
        await ReceivedAsync(admin, customer, 1120, "bank", (IdOf(invoice), 1120));

        var note = await ReturnedAsync(admin, invoice, 1);

        // 112 of the paid invoice is the customer's credit: a negative balance, an unallocated credit in the ageing.
        Assert.Equal(112m, Dec(note, "grandTotal"));
        Assert.Equal(-112m, Dec(await GetAsync(admin, $"{Customers}/{customer}"), "balance"));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"), "outstanding"));
        var ageing = await GetAsync(admin, "/v1/receivables/ageing");
        Assert.Equal((112m, -112m), (Dec(ageing.GetProperty("totals"), "unallocatedCredit"), Dec(ageing.GetProperty("totals"), "net")));

        // An invoice with a credit note is not cancelled: the note is the record (TS-030 step 7).
        var sameDay = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 2)));
        await ReturnedAsync(admin, sameDay, 1);
        await RefusedAsync(SendWithKeyAsync(admin, $"{Invoices}/{IdOf(sameDay)}/cancel", new { reason = "Entered twice", version = VersionOf(await GetAsync(admin, $"{Invoices}/{IdOf(sameDay)}")) }, Guid.NewGuid()), 422, "invoice-not-cancellable");

        var cancelled = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 2)));
        await ExpectAsync(SendWithKeyAsync(admin, $"{Invoices}/{IdOf(cancelled)}/cancel", new { reason = "Entered twice", version = VersionOf(await GetAsync(admin, $"{Invoices}/{IdOf(cancelled)}")) }, Guid.NewGuid()), HttpStatusCode.OK);
        await RefusedAsync(ReturnAsync(admin, cancelled, 1), 422, "invoice-cancelled");
        Assert.Equal(2, await CountAsync("credit_notes"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task ReturnedGoods_GoBackToTheirBatch_EvenWhenItHasExpiredSince()
    {
        SetDay(2026, 12, 1);
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-5", Held("B1", 10, expiry: "2026-12-31"));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 5)));

        SetDay(2027, 1, 20);
        admin = await AsAsync(AshaId);
        var note = await ReturnedAsync(admin, invoice, 2);

        Assert.Equal("2027-01-20", Str(note, "noteDate"));
        Assert.Equal(7m, await BatchQuantityAsync(goods.Batches["B1"]));
        // Expired stock is not for sale, but it is on hand again.
        Assert.Equal(1, await MovementsAsync("credit-note", IdOf(note)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public async Task ThreeReturnsOfALineWithADiscount_SumExactlyToTheTaxableOfTheLine()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-6", Held("B1", 10));
        var customer = IdOf(await BusinessAsync(admin));
        // 3 x 40.00 = 120.00 less a discount of 20.00: the taxable value 100.00 is stored on the line.
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 3, rate: 40, discount: 20)));
        Assert.Equal(100m, Dec(Lines(invoice)[0], "taxable"));

        var notes = new List<JsonElement>();
        for (var n = 0; n < 3; n++)
        {
            notes.Add(await ReturnedAsync(admin, invoice, 1));
        }

        Assert.Equal([33.33m, 33.33m, 33.34m], notes.Select(n => Dec(n, "taxableTotal")));
        Assert.Equal(100m, notes.Sum(n => Dec(n, "taxableTotal")));
        // Each note is whole rupees like an invoice: 33.33 + 4.00 = 37.33 -> 37.
        Assert.Equal([37m, 37m, 37m], notes.Select(n => Dec(n, "grandTotal")));
        Assert.Equal([-0.33m, -0.33m, -0.34m], notes.Select(n => Dec(n, "roundOff")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-218")]
    public async Task AFullReturnInSevenParts_ReversesExactlyTheTaxOfTheLine_InEveryComponent()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-12", Held("B1", 20));
        var customer = IdOf(await BusinessAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 7, rate: 10.07m)));

        var notes = new List<JsonElement>();
        for (var n = 0; n < 7; n++)
        {
            notes.Add(await ReturnedAsync(admin, invoice, 1));
        }

        Assert.Equal(Dec(invoice, "taxableTotal"), notes.Sum(n => Dec(n, "taxableTotal")));
        Assert.Equal(Dec(invoice, "cgstTotal"), notes.Sum(n => Dec(n, "cgstTotal")));
        Assert.Equal(Dec(invoice, "sgstTotal"), notes.Sum(n => Dec(n, "sgstTotal")));
        Assert.Equal(Dec(invoice, "igstTotal"), notes.Sum(n => Dec(n, "igstTotal")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-220")]
    public async Task TwoReturnsOfTheLastUnitsOfALine_AtTheSameTime_LetExactlyOneThrough()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-7", Held("B1", 500));
        var customer = IdOf(await BusinessAsync(admin));
        for (var iteration = 0; iteration < 25; iteration++)
        {
            var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 3)));
            var responses = await TogetherAsync(_ => ReturnAsync(admin, invoice, 3));
            try
            {
                Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], responses.Select(r => r.StatusCode).Order());
                await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.UnprocessableEntity), 422, "return-exceeds-sold");
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            Assert.Equal(3m, Dec(Lines(await GetAsync(admin, $"{Invoices}/{IdOf(invoice)}"))[0], "returnedQty"));
            Assert.Equal(1, await CountAsync($"credit_notes where sales_invoice_id = '{IdOf(invoice)}'"));
        }

        // Every unit went out once and came back once.
        Assert.Equal(500m, await OnHandAsync(admin, goods.StockItemId));
        await AssertLedgerAsync(goods.StockItemId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-220")]
    public async Task ARepeatedCreate_WithTheSameKey_GivesOneNote_AndAnotherBodyIsRefused()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-8", Held("B1", 20));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 5)));
        var key = Guid.NewGuid();

        var first = await ExpectAsync(ReturnAsync(admin, invoice, 2, key: key), HttpStatusCode.Created);
        var replay = await ExpectAsync(ReturnAsync(admin, invoice, 2, key: key), HttpStatusCode.Created);
        await RefusedAsync(ReturnAsync(admin, invoice, 1, key: key), 422, "idempotency-key-reused");
        await ExpectInvalidAsync(admin.PostAsJsonAsync(CreditNotes, new { salesInvoiceId = IdOf(invoice), reason = "No key", lines = new[] { new { salesInvoiceLineId = LineIdOf(invoice), quantity = 1 } } }), "Idempotency-Key");

        Assert.Equal(IdOf(first), IdOf(replay));
        Assert.Equal(1, await CountAsync("credit_notes"));
        Assert.Equal(17m, await OnHandAsync(admin, goods.StockItemId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-220")]
    public async Task TheCreditNotePdf_SaysCreditNote_AgainstTheInvoice_WithTheTypeAndTheTax_OnA4AndOnARoll()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-9", Held("B1", 20));
        var customer = IdOf(await BusinessAsync(admin));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10)));
        var note = await ReturnedAsync(admin, invoice, 2);

        foreach (var format in new[] { "a4", "thermal" })
        {
            var text = await PdfTextAsync(admin, $"{CreditNotes}/{IdOf(note)}/pdf?format={format}");
            Assert.Contains("Credit Note", text, StringComparison.Ordinal);
            Assert.Contains($"Against invoice {Str(invoice, "number")}", text, StringComparison.Ordinal);
            Assert.Contains("CN/2627/00001", text, StringComparison.Ordinal);
            Assert.Contains("B2B", text, StringComparison.Ordinal);
            Assert.Contains("12.00", text, StringComparison.Ordinal);
            Assert.Contains("224.00", text, StringComparison.Ordinal);
            Assert.Contains("Beta Traders", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Tax Invoice", text, StringComparison.Ordinal);
        }

        using var response = await admin.GetAsync($"{CreditNotes}/{IdOf(note)}/pdf?format=a5");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await admin.GetAsync($"{CreditNotes}/{Guid.NewGuid()}/pdf")).StatusCode == HttpStatusCode.NotFound);
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task AnInterStateReturn_ReversesIgst_AndTheTurnoverAndTheAgeingTakeTheNoteOff()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-10", Held("B1", 20));
        var customer = IdOf(await CustomerAsync(admin, "Far Away Traders", gstin: Gstin("27")));
        var invoice = await InvoicedAsync(admin, CreditBill(customer, Line(goods.ProductId, 10)));
        Assert.Equal((1000m, 0m, 0m, 120m, 1120m), Totals(invoice));

        var note = await ReturnedAsync(admin, invoice, 5);

        Assert.Equal(("inter-state", 500m, 60m, 560m), (Str(note, "supplyType"), Dec(note, "taxableTotal"), Dec(note, "igstTotal"), Dec(note, "grandTotal")));
        var turnover = await GetAsync(admin, "/v1/sales/turnover?financialYear=2627");
        Assert.Equal((1000m, 500m, 500m), (Dec(turnover.GetProperty("invoices"), "b2b"), Dec(turnover.GetProperty("creditNotes"), "b2b"), Dec(turnover.GetProperty("net"), "b2b")));
        Assert.Equal(("2026-11", 500m), (Str(turnover.GetProperty("months")[0], "month"), Dec(turnover.GetProperty("months")[0].GetProperty("net"), "total")));
        var ageing = await GetAsync(admin, "/v1/receivables/ageing");
        Assert.Equal(560m, Dec(ageing.GetProperty("totals"), "net"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-219")]
    public async Task CreditNotes_NeedTheirOwnPermission()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "CN-11", Held("B1", 5));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        var viewer = await StaffWithAsync("sales_invoices:view", "sales_returns:view");

        Assert.Empty(await ItemsAsync(viewer, CreditNotes));
        await RefusedAsync(ReturnAsync(viewer, invoice, 1), 403, "forbidden");
        await RefusedAsync((await StaffWithAsync("sales_invoices:view")).GetAsync(CreditNotes), 403, "forbidden");
        Assert.Equal(0, await CountAsync("credit_notes"));
    }
}
