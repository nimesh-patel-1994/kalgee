using Kalgee.Application.Common;
using Kalgee.Application.Masters;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Staff;
using Kalgee.Application.StockMasters;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.DevSeed;

/// <summary>
/// Sample purchasing records (MS-2.1, WB-2.1.5) for the first demo company, made through the same services as the API: two suppliers, two raw materials,
/// an approved order, a partial goods receipt, a bill with a part payment and a return, and a second bill left unpaid. All names and numbers are invented.
/// A company that already has a purchase order is left untouched, so the tool can be run again.
/// shortcut(BE-081): only the first demo company gets purchasing samples; upgrade if the demo script needs both.
/// </summary>
public sealed class PurchasingSampleSeeder
{
    private readonly IServiceScopeFactory _scopes;

    public PurchasingSampleSeeder(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    /// <returns>True when the samples were created now.</returns>
    public async Task<bool> SeedAsync(DemoCompany demo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(demo);
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<IAppDbContext>();
        var companyId = await db.Companies.Where(c => c.Pan == demo.Pan).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken);
        if (companyId is null)
        {
            return false;
        }

        var request = services.GetRequiredService<RequestContext>();
        request.CompanyId = companyId;
        if (await db.PurchaseOrders.AnyAsync(cancellationToken))
        {
            return false;
        }

        request.UserId = await db.Users.Where(u => u.CompanyId == companyId && u.Email == demo.AdminEmail).Select(u => u.Id).FirstAsync(cancellationToken);
        request.RoleKind = RoleKind.CompanyAdmin;

        var kg = await services.GetRequiredService<UnitService>().CreateAsync(new UnitWriteRequest { Code = "kg", Name = "Kilogram", Decimals = 3 }, cancellationToken);
        var suppliers = services.GetRequiredService<SupplierService>();
        var mills = await suppliers.CreateAsync(new SupplierWriteRequest { Name = "Sample Mills", StateCode = demo.StateCode, PaymentTermsDays = 30 }, cancellationToken);
        var traders = await suppliers.CreateAsync(new SupplierWriteRequest { Name = "Test Sugar Traders", StateCode = "27", PaymentTermsDays = 15 }, cancellationToken);
        var materials = services.GetRequiredService<RawMaterialService>();
        var flour = await materials.CreateAsync(new RawMaterialWriteRequest { Code = "RM-FLOUR", Name = "Sample Flour", UnitId = kg.Id }, cancellationToken);
        var sugar = await materials.CreateAsync(new RawMaterialWriteRequest { Code = "RM-SUGAR", Name = "Sample Sugar", UnitId = kg.Id }, cancellationToken);

        // The Company Admin submits, so the order is approved at once; 120 of 200 kg arrive.
        var orders = services.GetRequiredService<PurchaseOrderService>();
        var draft = await orders.CreateAsync(
            new PurchaseOrderRequest { SupplierId = mills.Id, Lines = [new PurchaseOrderLineRequest { StockItemId = flour.StockItemId, Quantity = 200, Rate = 40, IgstRate = 0 }] },
            cancellationToken);
        var (order, _) = await orders.SubmitAsync(draft.Id, new VersionOnlyRequest { Version = draft.Version }, cancellationToken);
        var receipt = await services.GetRequiredService<GoodsReceiptService>().CreateAsync(
            new GoodsReceiptRequest { PurchaseOrderId = order.Id, Lines = [new GoodsReceiptLineRequest { PurchaseOrderLineId = order.Lines[0].Id, Quantity = 120 }] },
            cancellationToken);

        // The supplier billed 41 a kilo for them; 2,000 is paid, and 10 kg go back.
        var bills = services.GetRequiredService<PurchaseBillService>();
        var bill = await bills.CreateAsync(
            new PurchaseBillRequest
            {
                SupplierId = mills.Id,
                SupplierBillNumber = "SM-1001",
                BillDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow.UtcDateTime),
                GoodsReceiptId = receipt.Id,
                Lines = [new PurchaseBillLineRequest { GoodsReceiptLineId = receipt.Lines[0].Id, Quantity = 120, Rate = 41, IgstRate = 0 }],
            },
            cancellationToken);
        await services.GetRequiredService<SupplierPaymentService>().CreateAsync(
            new SupplierPaymentRequest
            {
                SupplierId = mills.Id,
                Amount = 2000,
                Mode = PaymentMode.Bank,
                Reference = "DEMO-UTR-1",
                Allocations = [new AllocationWriteRequest { PurchaseBillId = bill.Id, Amount = 2000 }],
            },
            cancellationToken);
        await services.GetRequiredService<DebitNoteService>().CreateAsync(
            new DebitNoteRequest { PurchaseBillId = bill.Id, Reason = "Damaged bags", Lines = [new DebitNoteLineRequest { PurchaseBillLineId = bill.Lines[0].Id, Quantity = 10 }] },
            cancellationToken);

        // A direct bill that stays unpaid, for the payable ageing.
        await bills.CreateAsync(
            new PurchaseBillRequest
            {
                SupplierId = traders.Id,
                SupplierBillNumber = "TST-77",
                BillDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow.UtcDateTime),
                Lines = [new PurchaseBillLineRequest { StockItemId = sugar.StockItemId, Quantity = 50, Rate = 45, IgstRate = 0 }],
            },
            cancellationToken);
        return true;
    }
}
