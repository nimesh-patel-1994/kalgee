using Kalgee.Domain.Alerts;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", t =>
        {
            t.HasCheckConstraint("ck_purchase_orders_status", "status in ('draft', 'approved', 'partly-received', 'closed', 'cancelled')");
            t.HasCheckConstraint("ck_purchase_orders_approval", "approval in ('none', 'pending', 'rejected')");
            t.HasCheckConstraint("ck_purchase_orders_expected_date", "expected_date is null or expected_date >= order_date");
            t.HasCheckConstraint("ck_purchase_orders_amounts", "subtotal >= 0 and tax_total >= 0 and grand_total >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(o => o.Number).HasMaxLength(PurchaseOrder.MaxNumberLength).IsRequired();
        builder.Property(o => o.Status)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<PurchaseOrderStatus>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(o => o.Approval).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PurchaseOrderApproval>(v)).IsRequired();
        builder.Property(o => o.RejectionNote).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.Property(o => o.Notes).HasMaxLength(PurchaseOrder.MaxNotesLength);
        builder.Property(o => o.Subtotal).HasPrecision(18, 2);
        builder.Property(o => o.TaxTotal).HasPrecision(18, 2);
        builder.Property(o => o.GrandTotal).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(o => o.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(o => o.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApprovalRequest>().WithMany().HasForeignKey(o => o.ApprovalRequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockAlert>().WithMany().HasForeignKey(o => o.SourceAlertId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(o => new { o.CompanyId, o.Number }).IsUnique().HasDatabaseName("ux_purchase_orders_company_number");
        builder.HasIndex(o => new { o.CompanyId, o.Status, o.OrderDate, o.Id }).IsDescending(false, false, true, true)
            .HasDatabaseName("ix_purchase_orders_company_status_date");
        builder.HasIndex(o => o.CompanyId, "ix_purchase_orders_company_approval").HasFilter("approval = 'pending'")
            .HasDatabaseName("ix_purchase_orders_company_approval");
        builder.HasIndex(o => new { o.CompanyId, o.SourceAlertId }).IsUnique()
            .HasFilter("source_alert_id is not null and status <> 'cancelled'").HasDatabaseName("ux_purchase_orders_company_source_alert");
        builder.HasIndex(o => new { o.CompanyId, o.SupplierId, o.OrderDate }).IsDescending(false, false, true)
            .HasDatabaseName("ix_purchase_orders_company_supplier");
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", t =>
        {
            t.HasCheckConstraint("ck_purchase_order_lines_quantity", "quantity > 0 and rate >= 0");
            t.HasCheckConstraint("ck_purchase_order_lines_received", "received_qty >= 0 and received_qty <= quantity");
            t.HasCheckConstraint("ck_purchase_order_lines_billed", "billed_qty >= 0 and billed_qty <= received_qty");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.ReceivedQty).HasPrecision(18, 3);
        builder.Property(l => l.BilledQty).HasPrecision(18, 3);
        builder.Property(l => l.Rate).HasPrecision(18, 4);
        builder.Property(l => l.IgstRate).HasPrecision(5, 2);
        builder.Property(l => l.CgstRate).HasPrecision(6, 3);
        builder.Property(l => l.SgstRate).HasPrecision(6, 3);
        builder.Property(l => l.Taxable).HasPrecision(18, 2);
        builder.Property(l => l.TaxAmount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.PurchaseOrderId, l.StockItemId }).IsUnique().HasDatabaseName("ux_purchase_order_lines_order_item");
    }
}

internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts");
        builder.ConfigureEntity();
        builder.Property(r => r.Number).HasMaxLength(PurchaseOrder.MaxNumberLength).IsRequired();
        builder.Property(r => r.ChallanNumber).HasMaxLength(GoodsReceipt.MaxChallanLength);
        builder.Property(r => r.Notes).HasMaxLength(GoodsReceipt.MaxNotesLength);
        builder.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(r => r.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(r => r.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique().HasDatabaseName("ux_goods_receipts_company_number");
        builder.HasIndex(r => new { r.CompanyId, r.PurchaseOrderId, r.ReceivedOn }).IsDescending(false, false, true)
            .HasDatabaseName("ix_goods_receipts_company_po");
    }
}

internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines", t =>
        {
            t.HasCheckConstraint("ck_goods_receipt_lines_quantity", "quantity > 0 and unit_cost >= 0");
            t.HasCheckConstraint("ck_goods_receipt_lines_holding", "(inventory_lot_id is null) <> (stock_batch_id is null)");
            t.HasCheckConstraint("ck_goods_receipt_lines_billed", "billed_qty >= 0 and billed_qty <= quantity");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.BilledQty).HasPrecision(18, 3);
        builder.Property(l => l.UnitCost).HasPrecision(18, 4);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GoodsReceipt>().WithMany().HasForeignKey(l => l.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(l => l.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(l => l.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(l => l.StockBatchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class GoodsReceiptPhotoConfiguration : IEntityTypeConfiguration<GoodsReceiptPhoto>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptPhoto> builder)
    {
        builder.ToTable("goods_receipt_photos");
        builder.HasKey(p => new { p.GoodsReceiptId, p.FileId });
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GoodsReceipt>().WithMany().HasForeignKey(p => p.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(p => p.FileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.CompanyId, p.FileId }).IsUnique().HasDatabaseName("ux_goods_receipt_photos_company_file");
    }
}

internal sealed class PurchaseBillConfiguration : IEntityTypeConfiguration<PurchaseBill>
{
    public void Configure(EntityTypeBuilder<PurchaseBill> builder)
    {
        builder.ToTable("purchase_bills", t =>
        {
            t.HasCheckConstraint("ck_purchase_bills_round_off", "round_off >= -0.99 and round_off <= 0.99");
            t.HasCheckConstraint("ck_purchase_bills_amounts", "freight >= 0 and other_charges >= 0 and grand_total >= 0");
            t.HasCheckConstraint("ck_purchase_bills_supply_type", "supply_type in ('intra-state', 'inter-state')");
        });
        builder.ConfigureEntity();
        builder.Property(b => b.Number).HasMaxLength(PurchaseOrder.MaxNumberLength).IsRequired();
        builder.Property(b => b.SupplierBillNumber).HasMaxLength(PurchaseBill.MaxSupplierBillNumberLength).IsRequired();
        builder.Property(b => b.SupplierGstin).HasMaxLength(15);
        builder.Property(b => b.SupplierStateCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(b => b.SupplyType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<SupplyType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(b => b.Freight).HasPrecision(18, 2);
        builder.Property(b => b.FreightIgstRate).HasPrecision(5, 2);
        builder.Property(b => b.FreightCgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.FreightSgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.FreightIgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.OtherCharges).HasPrecision(18, 2);
        builder.Property(b => b.OtherChargesIgstRate).HasPrecision(5, 2);
        builder.Property(b => b.OtherChargesCgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.OtherChargesSgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.OtherChargesIgstAmount).HasPrecision(18, 2);
        builder.Property(b => b.RoundOff).HasPrecision(3, 2);
        builder.Property(b => b.Subtotal).HasPrecision(18, 2);
        builder.Property(b => b.CgstTotal).HasPrecision(18, 2);
        builder.Property(b => b.SgstTotal).HasPrecision(18, 2);
        builder.Property(b => b.IgstTotal).HasPrecision(18, 2);
        builder.Property(b => b.GrandTotal).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(b => b.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(b => b.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GoodsReceipt>().WithMany().HasForeignKey(b => b.GoodsReceiptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(b => b.AttachmentFileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => new { b.CompanyId, b.Number }).IsUnique().HasDatabaseName("ux_purchase_bills_company_number");
        builder.HasIndex(b => new { b.CompanyId, b.SupplierId, b.BillDate, b.Id }).HasDatabaseName("ix_purchase_bills_company_supplier_date");
        builder.HasIndex(b => new { b.CompanyId, b.BillDate, b.Id }).IsDescending(false, true, true).HasDatabaseName("ix_purchase_bills_company_date");
        builder.HasIndex(b => new { b.CompanyId, b.GoodsReceiptId }).HasFilter("goods_receipt_id is not null")
            .HasDatabaseName("ix_purchase_bills_company_grn");
        builder.HasIndex(b => new { b.CompanyId, b.AttachmentFileId }).IsUnique().HasFilter("attachment_file_id is not null")
            .HasDatabaseName("ux_purchase_bills_company_attachment");
    }
}

internal sealed class PurchaseBillLineConfiguration : IEntityTypeConfiguration<PurchaseBillLine>
{
    public void Configure(EntityTypeBuilder<PurchaseBillLine> builder)
    {
        builder.ToTable("purchase_bill_lines", t =>
        {
            t.HasCheckConstraint("ck_purchase_bill_lines_quantity", "quantity > 0 and rate >= 0 and discount >= 0 and taxable >= 0");
            t.HasCheckConstraint("ck_purchase_bill_lines_holding", "(inventory_lot_id is null) <> (stock_batch_id is null)");
            t.HasCheckConstraint("ck_purchase_bill_lines_returned", "returned_qty >= 0 and returned_qty <= quantity");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.ReturnedQty).HasPrecision(18, 3);
        builder.Property(l => l.Rate).HasPrecision(18, 4);
        builder.Property(l => l.NetRate).HasPrecision(18, 4);
        builder.Property(l => l.HsnCode).HasMaxLength(8);
        builder.Property(l => l.Discount).HasPrecision(18, 2);
        builder.Property(l => l.Taxable).HasPrecision(18, 2);
        builder.Property(l => l.IgstRate).HasPrecision(5, 2);
        builder.Property(l => l.CgstRate).HasPrecision(6, 3);
        builder.Property(l => l.SgstRate).HasPrecision(6, 3);
        builder.Property(l => l.CgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.SgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.IgstAmount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseBill>().WithMany().HasForeignKey(l => l.PurchaseBillId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(l => l.GoodsReceiptLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(l => l.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(l => l.StockBatchId).OnDelete(DeleteBehavior.Restrict);
    }
}
