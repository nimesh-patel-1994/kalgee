using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.Purchasing;

/// <summary>Supplier payments: full, partial and advance, their allocation to bills under the bill locks (TS-028 steps 2 to 4). Test data only.</summary>
[Trait("Batch", "WB-2.1.4")]
public sealed class SupplierPaymentTests : PayablesTestBase
{
    public SupplierPaymentTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-187")]
    public async Task APartialPayment_LeavesTheRestOutstanding_OnTheBillAndInTheLedger()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var bill = await BillAsync(admin, supplier, "S-1", material, 100, 100);
        Assert.Equal((10000m, 10000m), (Dec(bill, "grandTotal"), Dec(bill, "outstanding")));

        var payment = await PaidAsync(admin, supplier, 4000, (IdOf(bill), 4000));

        Assert.Equal(("PAY/2627/00001", 4000m, 4000m, 0m, "bank", "UTR-1"), (
            Str(payment, "number"), Dec(payment, "amount"), Dec(payment, "allocatedAmount"), Dec(payment, "unallocatedAmount"), Str(payment, "mode"), Str(payment, "reference")));
        var allocation = payment.GetProperty("allocations")[0];
        Assert.Equal((Str(bill, "number"), 4000m), (Str(allocation, "purchaseBillNumber"), Dec(allocation, "amount")));
        var read = await GetAsync(admin, $"{Bills}/{IdOf(bill)}");
        Assert.Equal((6000m, 4000m, 0m), (Dec(read, "outstanding"), Dec(read, "paidAmount"), Dec(read, "debitNoteTotal")));
        var ledger = await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger");
        Assert.Equal((0m, 6000m), (Dec(ledger, "openingBalance"), Dec(ledger, "closingBalance")));
        Assert.Equal([("bill", 0m, 10000m, 10000m), ("payment", 4000m, 0m, 6000m)], ledger.GetProperty("items").EnumerateArray()
            .Select(i => (Str(i, "documentType")!, Dec(i, "debit"), Dec(i, "credit"), Dec(i, "balance"))));
        Assert.Equal("UTR-1", Str(ledger.GetProperty("items")[1], "reference"));
        var open = await ItemsAsync(admin, $"{Bills}?status=open");
        Assert.Equal(6000m, Dec(Assert.Single(open), "outstanding"));
        Assert.Empty(await ItemsAsync(admin, $"{Bills}?status=paid"));

        // Paying the rest closes the bill.
        await PaidAsync(admin, supplier, 6000, (IdOf(bill), 6000));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"{Bills}/{IdOf(bill)}"), "outstanding"));
        Assert.Empty(await ItemsAsync(admin, $"{Bills}?status=open"));
        Assert.Single(await ItemsAsync(admin, $"{Bills}?status=paid"));
        Assert.Equal(0m, Dec(await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger"), "closingBalance"));
        Assert.Equal(2, (await ItemsAsync(admin, $"{Payments}?supplierId={supplier}")).Count);
        Assert.Equal(IdOf(payment), IdOf(await GetAsync(admin, $"{Payments}/{IdOf(payment)}")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-190")]
    public async Task AnAdvance_IsSetAgainstALaterBill_AndWhatIsLeftIsTheSuppliersCredit()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);

        var advance = await PaidAsync(admin, supplier, 5000);
        Assert.Equal((0m, 5000m, 0), (Dec(advance, "allocatedAmount"), Dec(advance, "unallocatedAmount"), advance.GetProperty("allocations").GetArrayLength()));
        Assert.Equal(-5000m, Dec(await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger"), "closingBalance"));
        Assert.Single(await ItemsAsync(admin, $"{Payments}?unallocatedOnly=true"));

        var bill = await BillAsync(admin, supplier, "S-1", material, 30, 100);
        var settled = await ExpectAsync(AllocateAsync(admin, advance, (IdOf(bill), 3000)), HttpStatusCode.OK);

        Assert.Equal((3000m, 2000m, 1), (Dec(settled, "allocatedAmount"), Dec(settled, "unallocatedAmount"), settled.GetProperty("allocations").GetArrayLength()));
        var read = await GetAsync(admin, $"{Bills}/{IdOf(bill)}");
        Assert.Equal((0m, 3000m), (Dec(read, "outstanding"), Dec(read, "paidAmount")));
        Assert.Equal(-2000m, Dec(await GetAsync(admin, $"/v1/suppliers/{supplier}/ledger"), "closingBalance"));
        var ageing = await GetAsync(admin, $"/v1/payables/ageing?asOf={Today}");
        Assert.Equal((0m, 2000m, -2000m), (Dec(ageing.GetProperty("totals"), "over90"), Dec(ageing.GetProperty("totals"), "unallocatedCredit"), Dec(ageing.GetProperty("totals"), "net")));

        // Nothing is left on the bill, so the second allocation is refused for that first.
        using (var over = await AllocateAsync(admin, advance, (IdOf(bill), 3000)))
        {
            var problem = await over.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((422, "allocation-exceeds-outstanding", 0m), ((int)over.StatusCode, Str(problem, "code"), Dec(problem, "outstanding")));
        }

        Assert.Equal(2000m, Dec(await GetAsync(admin, $"{Payments}/{IdOf(advance)}"), "unallocatedAmount"));
        Assert.Equal("3000.00", await ScalarAsync($"select allocated_amount::text from supplier_payments where id = '{IdOf(advance)}'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-191")]
    public async Task Allocations_StayWithinThePayment_AndWithinTheBillsSupplier()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var other = await SupplierAsync(admin, name: "Other Mills");
        var material = await RawMaterialAsync(admin);
        var bill = await BillAsync(admin, supplier, "S-1", material, 50, 100);
        var foreign = await BillAsync(admin, other, "S-1", material, 10, 100);

        using (var above = await PayAsync(admin, supplier, 1000, (IdOf(bill), 1500)))
        {
            var problem = await above.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((422, "allocation-exceeds-payment", 1000m), ((int)above.StatusCode, Str(problem, "code"), Dec(problem, "unallocated")));
        }

        await ExpectProblemAsync(PayAsync(admin, supplier, 1000, (IdOf(foreign), 500)), 422, "allocation-supplier-mismatch");
        await ExpectProblemAsync(PayAsync(admin, supplier, 1000, (IdOf(bill), 5001)), 422, "allocation-exceeds-outstanding");
        await ExpectProblemAsync(PayAsync(admin, supplier, 1000, (Guid.NewGuid(), 500)), 404, "not-found");
        Assert.Equal("0", await ScalarAsync("select count(*)::text from supplier_payments"));

        var payment = await PaidAsync(admin, supplier, 1000);
        await ExpectProblemAsync(AllocateAsync(admin, payment, (IdOf(bill), 1500)), 422, "allocation-exceeds-payment");
        await ExpectProblemAsync(AllocateAsync(admin, payment, (IdOf(foreign), 500)), 422, "allocation-supplier-mismatch");
        Assert.Equal("1000.00 0", await ScalarAsync("select (amount - allocated_amount)::text || ' ' || (select count(*) from payment_allocations)::text from supplier_payments"));

        // The allocation rows cannot be changed or removed by the application.
        await SettleAsync(admin, payment, bill);
        foreach (var sql in new[] { "update payment_allocations set amount = 1", "delete from payment_allocations" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync(sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-191")]
    public async Task TwoPaymentsForTheLastOfABill_GiveExactlyOne_AndTwoAllocationsOfOnePaymentToo()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        for (var i = 1; i <= 10; i++)
        {
            var bill = await BillAsync(admin, supplier, $"S-{i}", material, 20, 100);
            await PaidAsync(admin, supplier, 1000, (IdOf(bill), 1000));

            var responses = await TogetherAsync(_ => PayAsync(admin, supplier, 1000, (IdOf(bill), 1000)));
            var statuses = responses.Select(r => r.StatusCode).Order().ToArray();
            var refused = responses.Single(r => r.StatusCode != HttpStatusCode.Created);
            var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
            foreach (var response in responses)
            {
                response.Dispose();
            }

            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], statuses);
            Assert.Equal("allocation-exceeds-outstanding", Str(problem, "code"));
            Assert.Equal("2000.00 2", await ScalarAsync(
                $"select sum(amount)::text || ' ' || count(*)::text from payment_allocations where purchase_bill_id = '{IdOf(bill)}'"));
            Assert.Equal(0m, Dec(await GetAsync(admin, $"{Bills}/{IdOf(bill)}"), "outstanding"));
        }

        // One payment of 5,000 and two bills of 3,000: its two allocations cannot both take 3,000.
        var first = await BillAsync(admin, supplier, "T-1", material, 30, 100);
        var second = await BillAsync(admin, supplier, "T-2", material, 30, 100);
        var advance = await PaidAsync(admin, supplier, 5000);
        var results = await TogetherAsync(n => AllocateAsync(admin, advance, (IdOf(n == 0 ? first : second), 3000)));
        var codes = results.Select(r => r.StatusCode).Order().ToArray();
        foreach (var response in results)
        {
            response.Dispose();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity], codes);
        Assert.Equal("3000.00", await ScalarAsync($"select allocated_amount::text from supplier_payments where id = '{IdOf(advance)}'"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-191")]
    public async Task APaymentIsCheckedAndSavedOnce_AndStaffNeedTheirOwnPermissions()
    {
        var admin = await AsAsync(AshaId);
        var supplier = await SupplierAsync(admin);
        var material = await RawMaterialAsync(admin);
        var bill = await BillAsync(admin, supplier, "S-1", material, 10, 100);

        var key = Guid.NewGuid();
        var body = new { supplierId = supplier, amount = 700, mode = "cash", note = "Part payment", allocations = new[] { new { purchaseBillId = IdOf(bill), amount = 700 } } };
        var first = await ExpectAsync(SendWithKeyAsync(admin, Payments, body, key), HttpStatusCode.Created);
        var replay = await ExpectAsync(SendWithKeyAsync(admin, Payments, body, key), HttpStatusCode.Created);
        Assert.Equal((IdOf(first), Str(first, "number")), (IdOf(replay), Str(replay, "number")));
        Assert.Equal("1 1", await ScalarAsync("select (select count(*) from supplier_payments)::text || ' ' || (select count(*) from payment_allocations)::text"));
        await ExpectProblemAsync(SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5, mode = "cash" }, key), 422, "idempotency-key-reused");
        using (var noKey = await admin.PostAsJsonAsync(Payments, body))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        }

        using (var bitcoin = await SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5, mode = "bitcoin" }, Guid.NewGuid()))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bitcoin.StatusCode);
        }

        await ExpectInvalidAsync(SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 0, mode = "cash" }, Guid.NewGuid()), "amount");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5.005m, mode = "cash" }, Guid.NewGuid()), "amount");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5, mode = "cash", paidOn = "2099-01-01" }, Guid.NewGuid()), "paidOn");
        await ExpectInvalidAsync(SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5, mode = "cash", reference = new string('R', 41) }, Guid.NewGuid()), "reference");
        await ExpectInvalidAsync(
            SendWithKeyAsync(admin, Payments, new { supplierId = supplier, amount = 5, mode = "cash", allocations = new[] { new { purchaseBillId = IdOf(bill), amount = 1 }, new { purchaseBillId = IdOf(bill), amount = 1 } } }, Guid.NewGuid()),
            "allocations");
        await ExpectProblemAsync(SendWithKeyAsync(admin, Payments, new { supplierId = Guid.NewGuid(), amount = 5, mode = "cash" }, Guid.NewGuid()), 404, "not-found");
        await ExpectInvalidAsync(AllocateAsync(admin, first), "allocations");
        await ExpectProblemAsync(SendWithKeyAsync(admin, $"{Payments}/{Guid.NewGuid()}/allocations", new { allocations = new[] { new { purchaseBillId = IdOf(bill), amount = 1 } } }, Guid.NewGuid()), 404, "not-found");
        Assert.Equal("true", await ScalarAsync($"select (count(*) > 0)::text from audit_log where entity_type = 'supplierPayment' and entity_id = '{IdOf(first)}'"));

        var viewer = await StaffWithAsync("supplier_payments:view");
        await ExpectAsync(viewer.GetAsync($"{Payments}/{IdOf(first)}"), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync($"/v1/suppliers/{supplier}/ledger"), HttpStatusCode.OK);
        await ExpectAsync(viewer.GetAsync("/v1/payables/ageing"), HttpStatusCode.OK);
        foreach (var refused in new[] { await PayAsync(viewer, supplier, 5), await AllocateAsync(viewer, first, (IdOf(bill), 1)) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }

        var returns = await StaffWithAsync("purchase_returns:view", "purchase_returns:create");
        foreach (var refused in new[] { await returns.GetAsync(Payments), await returns.GetAsync($"/v1/suppliers/{supplier}/ledger"), await returns.GetAsync("/v1/payables/ageing") })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            refused.Dispose();
        }

        var stranger = await AsAsync(ChitraId);
        await ExpectProblemAsync(stranger.GetAsync($"{Payments}/{IdOf(first)}"), 404, "not-found");
        await ExpectProblemAsync(PayAsync(stranger, supplier, 5), 404, "not-found");
        await ExpectProblemAsync(AllocateAsync(stranger, first, (IdOf(bill), 1)), 404, "not-found");
        Assert.Empty(await ItemsAsync(stranger, Payments));
    }

    private static async Task SettleAsync(HttpClient admin, JsonElement payment, JsonElement bill) =>
        await ExpectAsync(AllocateAsync(admin, payment, (IdOf(bill), 400)), HttpStatusCode.OK);
}
