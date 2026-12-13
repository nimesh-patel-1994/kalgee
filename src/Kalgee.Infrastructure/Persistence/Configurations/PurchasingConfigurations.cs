using Kalgee.Domain.Alerts;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Stock;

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
