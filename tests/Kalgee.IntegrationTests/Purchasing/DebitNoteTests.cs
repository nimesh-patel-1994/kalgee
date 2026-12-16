using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Debit notes: supplier returns from the bill line's own lot or batch, tax reversed at the bill's rates (TS-028 step 1). Test data only.</summary>
[Trait("Batch", "WB-2.1.4")]
public sealed class DebitNoteTests : PayablesTestBase
{
    public DebitNoteTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-188")]
    public async Task AReturn_TakesStockFromTheBilledLot_ReversesTheTaxAtTheBillsRates_AndReducesTheBalance()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var order = await ApprovedAsync(admin, supplier, (material, 100, 50m));
        var receipt = await ReceivedAsync(admin, order, 100);
        var lot = receipt.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
        var bill = await BilledAsync(admin, OnReceipt(supplier, "S-1", receipt, 100, 55, igst: 12));
        Assert.Equal(6160m, Dec(bill, "grandTotal"));

        var note = await ExpectAsync(ReturnAsync(admin, bill, 5), HttpStatusCode.Created);

        Assert.Equal(("DN/2627/00001", 275m, 16.5m, 16.5m, 0m, 308m), (
            Str(note, "number"), Dec(note, "taxableTotal"), Dec(note, "cgstTotal"), Dec(note, "sgstTotal"), Dec(note, "igstTotal"), Dec(note, "grandTotal")));
        var line = note.GetProperty("lines")[0];
        Assert.Equal((5m, 55m, 275m, 6m, 6m, 16.5m), (
            Dec(line, "quantity"), Dec(line, "netRate"), Dec(line, "taxable"),
            Dec(line.GetProperty("tax"), "cgstRate"), Dec(line.GetProperty("tax"), "sgstRate"), Dec(line.GetProperty("tax"), "cgstAmount")));
        Assert.Equal(Str(bill.GetProperty("lines")[0], "holdingNumber"), Str(line, "holdingNumber"));
        Assert.Equal(95m, await OnHandAsync(admin, material));
        Assert.Equal("95.000", await ScalarAsync($"select qty_on_hand::text from inventory_lots where id = '{lot}'"));
        Assert.Equal("return -5.000 debit-note", await ScalarAsync(
            $"select movement_source || ' ' || qty_delta::text || ' ' || source_type from stock_movements where source_id = '{IdOf(note)}'"));
        Assert.Equal("5.000", await ScalarAsync($"select returned_qty::text from purchase_bill_lines where purchase_bill_id = '{IdOf(bill)}'"));
        // The price history and the lot's cost stay as the bill made them.
        Assert.Equal("55.0000 1", await ScalarAsync(
            $"select (select unit_cost from inventory_lots where id = '{lot}')::text || ' ' || (select count(*) from price_history where stock_item_id = '{material}')::text"));
        var read = await GetAsync(admin, $"{Bills}/{IdOf(bill)}");
        Assert.Equal((5852m, 308m, 0m, 5m), (Dec(read, "outstanding"), Dec(read, "debitNoteTotal"), Dec(read, "paidAmount"), Dec(read.GetProperty("lines")[0], "returnedQty")));
        var ledger = await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger");
        Assert.Equal(5852m, Dec(ledger, "closingBalance"));
        await AssertLedgerAsync(material);

        // More than what is still billed and not returned: refused, nothing changes.
        using (var over = await ReturnAsync(admin, bill, 96))
        {
            var problem = await over.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((422, "return-exceeds-billed", 95m, 96m), ((int)over.StatusCode, Str(problem, "code"), Dec(problem, "returnable"), Dec(problem, "requested")));
        }

        Assert.Equal("1 95.000", await ScalarAsync(
            $"select (select count(*) from debit_notes)::text || ' ' || (select on_hand_qty from stock_items where id = '{material}')::text"));

        // The rest of the line goes back too; after that the line has nothing left to return.
        await ExpectAsync(ReturnAsync(admin, bill, 95), HttpStatusCode.Created);
        await ExpectProblemAsync(ReturnAsync(admin, bill, 1), 422, "return-exceeds-billed");
        Assert.Equal(0m, await OnHandAsync(admin, material));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-188")]
    public async Task AReturnOfADirectBillOfAProduct_TakesTheStockFromThatBatch()
    {
        var (admin, _, goods) = await ProductAsync();
        var supplier = await SupplierAsync(admin, "27", "Other Mills", gstin: null);
        var bill = await BilledAsync(
            admin,
            Direct(supplier, "S-1", null, new { stockItemId = goods, quantity = 10, rate = 40, igstRate = 12, holding = new { expiryDate = "2030-12-31" } }));
        var batch = bill.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();

        var note = await ExpectAsync(ReturnAsync(admin, bill, 5), HttpStatusCode.Created);

        // Between states the whole tax is IGST at the bill's rate.
        Assert.Equal((200m, 0m, 0m, 24m, 224m), (Dec(note, "taxableTotal"), Dec(note, "cgstTotal"), Dec(note, "sgstTotal"), Dec(note, "igstTotal"), Dec(note, "grandTotal")));
        Assert.Equal("5.000", await ScalarAsync($"select qty_on_hand::text from stock_batches where id = '{batch}'"));
        Assert.Equal("return -5.000", await ScalarAsync($"select movement_source || ' ' || qty_delta::text from stock_movements where source_id = '{IdOf(note)}'"));
        Assert.Equal(5m, await OnHandAsync(admin, goods));
        var listed = await ItemsAsync(admin, $"{DebitNotes}?purchaseBillId={IdOf(bill)}");
        Assert.Equal([IdOf(note)], listed.Select(IdOf));
        Assert.Equal(Str(note, "number"), Str(await GetAsync(admin, $"{DebitNotes}/{IdOf(note)}"), "number"));
        Assert.Empty(await ItemsAsync(admin, $"{DebitNotes}?supplierId={Guid.NewGuid()}"));
        await AssertLedgerAsync(goods);
    }

    [Fact]
    [Trait("Scenario", "BE-T-189")]
    public async Task AReturnLargerThanWhatIsLeftInTheLot_IsRefused_AndNothingChanges()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var bill = await BillAsync(admin, supplier, "S-1", material, 10, 20, igst: 12);
        var lot = bill.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
        // Seven were used; three are left.
        await ExpectAsync(AdjustAsync(admin, material, "reduce", 7, lot), HttpStatusCode.Created);

        await ExpectProblemAsync(ReturnAsync(admin, bill, 5), 422, "insufficient-stock");

        Assert.Equal("0 0.000 3.000", await ScalarAsync(
            $"select (select count(*) from debit_notes)::text || ' ' || (select returned_qty from purchase_bill_lines where purchase_bill_id = '{IdOf(bill)}')::text || ' ' || (select qty_on_hand from inventory_lots where id = '{lot}')::text"));
        var read = await GetAsync(admin, $"{Bills}/{IdOf(bill)}");
        Assert.Equal((224m, 0m), (Dec(read, "outstanding"), Dec(read, "debitNoteTotal")));
        Assert.Equal(3m, await OnHandAsync(admin, material));
        await ExpectAsync(ReturnAsync(admin, bill, 3), HttpStatusCode.Created);
        Assert.Equal(0m, await OnHandAsync(admin, material));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-189")]
    public async Task TwoReturnsOfTheLastStockOfALot_GiveExactlyOne_AndTheStockIsNeverNegative()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        for (var i = 1; i <= 25; i++)
        {
            var bill = await BillAsync(admin, supplier, $"S-{i}", material, 10, 20);
            var lot = bill.GetProperty("lines")[0].GetProperty("holdingId").GetGuid();
            await ExpectAsync(AdjustAsync(admin, material, "reduce", 7, lot), HttpStatusCode.Created);

            var responses = await TogetherAsync(_ => ReturnAsync(admin, bill, 3));
            var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
            var refused = responses.Single(r => r.StatusCode != HttpStatusCode.Created);
            var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
            foreach (var response in responses)
            {
                response.Dispose();
            }

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], statuses);
            Assert.Equal("insufficient-stock", Str(problem, "code"));
            Assert.Equal($"{i} 3.000 0.000", await ScalarAsync(
                $"select (select count(*) from debit_notes)::text || ' ' || (select returned_qty from purchase_bill_lines where purchase_bill_id = '{IdOf(bill)}')::text || ' ' || (select qty_on_hand from inventory_lots where id = '{lot}')::text"));
        }

        Assert.Equal("0.000", await ScalarAsync("select min(qty_on_hand)::text from inventory_lots"));
        await AssertLedgerAsync(material);
    }

    [Fact]
    [Trait("Scenario", "BE-T-188")]
    public async Task TheRequestIsChecked_TheKeyMakesOneNote_AndTheLogIsKept()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var bill = await BillAsync(admin, supplier, "S-1", material, 10, 20);

        await ExpectInvalidAsync(ReturnAsync(admin, bill, 0), "lines[0].quantity");
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, DebitNotes, ReturnBody(bill, 1, reason: "x"), Guid.NewGuid()),
            "reason");
        var lineId = bill.GetProperty("lines")[0].GetProperty("id").GetGuid();
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, DebitNotes, new { purchaseBillId = IdOf(bill), reason = "Wrong goods", noteDate = "2099-01-01", lines = new[] { new { purchaseBillLineId = lineId, quantity = 1 } } }, Guid.NewGuid()),
            "noteDate");
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, DebitNotes, new { purchaseBillId = IdOf(bill), reason = "Wrong goods", lines = new[] { new { purchaseBillLineId = lineId, quantity = 1 }, new { purchaseBillLineId = lineId, quantity = 1 } } }, Guid.NewGuid()),
            "lines");
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, DebitNotes, new { purchaseBillId = IdOf(bill), reason = "Wrong goods", lines = new[] { new { purchaseBillLineId = Guid.NewGuid(), quantity = 1 } } }, Guid.NewGuid()),
            "lines");
        await ExpectProblemAsync(SendWithKeyAsync(admin, DebitNotes, new { purchaseBillId = Guid.NewGuid(), reason = "Wrong goods", lines = new[] { new { purchaseBillLineId = lineId, quantity = 1 } } }, Guid.NewGuid()), 404, "not-found");
        using (var noKey = await admin.PostAsJsonAsync(DebitNotes, ReturnBody(bill, 1)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        }

        var key = Guid.NewGuid();
        var body = ReturnBody(bill, 2);
        var first = await ExpectAsync(SendWithKeyAsync(admin, DebitNotes, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, DebitNotes, body, key), HttpStatusCode.Created);
        Assert.Equal((IdOf(first), Str(first, "number")), (IdOf(replay), Str(replay, "number")));
        await ExpectProblemAsync(SendWithKeyAsync(admin, DebitNotes, ReturnBody(bill, 3), key), 422, "idempotency-key-reused");
        Assert.Equal("1 8.000", await ScalarAsync($"select (select count(*) from debit_notes)::text || ' ' || (select on_hand_qty from stock_items where id = '{material}')::text"));
        Assert.Equal("true", await ScalarAsync($"select (count(*) > 0)::text from audit_log where entity_type = 'debitNote' and entity_id = '{IdOf(first)}'"));

        var viewer = await StaffWithAsync("purchase_returns:view");
        await ExpectAsync(viewer.GetAsync($"{DebitNotes}/{IdOf(first)}"), HttpStatusCode.OK);
        using (var refused = await ReturnAsync(viewer, bill, 1))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        var nobody = await StaffWithAsync("purchase_bills:view");
        using (var refused = await nobody.GetAsync(DebitNotes))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        var stranger = await AsAsync(ChitraId);
        await ExpectProblemAsync(stranger.GetAsync($"{DebitNotes}/{IdOf(first)}"), 404, "not-found");
        await ExpectProblemAsync(ReturnAsync(stranger, bill, 1), 404, "not-found");
        Assert.Empty(await ItemsAsync(stranger, DebitNotes));
        Assert.Equal(8m, await OnHandAsync(admin, material));
    }

    [Fact]
    [Trait("Scenario", "BE-T-188")]
    public async Task AFullReturnOfALineWithAFineNetRate_ReversesExactlyTheBillsTaxable_AndPartialReturnsSumToIt()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        // 30,000 x 0.0034 less 2 = 100.00; the 4-decimal net rate 0.0033 would reverse only 99.00.
        var bill = await BilledAsync(admin, Direct(supplier, "S-1", null, new { stockItemId = material, quantity = 30000, rate = 0.0034m, discount = 2, igstRate = 12 }));
        Assert.Equal(100m, Dec(bill.GetProperty("lines")[0], "taxable"));

        var full = await ExpectAsync(ReturnAsync(admin, bill, 30000), HttpStatusCode.Created);
        Assert.Equal((100m, 112m), (Dec(full, "taxableTotal"), Dec(full, "grandTotal")));

        var other = await BilledAsync(admin, Direct(supplier, "S-2", null, new { stockItemId = material, quantity = 30000, rate = 0.0034m, discount = 2, igstRate = 12 }));
        var first = await ExpectAsync(ReturnAsync(admin, other, 10001), HttpStatusCode.Created);
        var second = await ExpectAsync(ReturnAsync(admin, other, 19999), HttpStatusCode.Created);
        Assert.Equal(33.34m, Dec(first, "taxableTotal"));
        Assert.Equal((100m, 112m), (Dec(first, "taxableTotal") + Dec(second, "taxableTotal"), Dec(first, "grandTotal") + Dec(second, "grandTotal")));
        await AssertLedgerAsync(material);
    }
}
