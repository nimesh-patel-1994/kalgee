using Kalgee.Domain.Alerts;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Products;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables of the stock engine (TS-017, tech spec 3.3 and 3.7). The FEFO indexes (NULLS LAST, partial), the append-only trigger and the
// grants are in SchemaSql.StockEngine.

internal static class HoldingMapping
{
    public static void Configure<T>(EntityTypeBuilder<T> builder, string numberColumn)
        where T : StockHolding
    {
        builder.ConfigureEntity();
        builder.Property(h => h.Number).HasColumnName(numberColumn).HasMaxLength(StockHolding.MaxNumberLength).IsRequired();
        builder.Property(h => h.QtyOnHand).HasPrecision(18, 3);
        builder.Property(h => h.UnitCost).HasPrecision(18, 4);
        builder.Property(h => h.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<HoldingStatus>(v)).IsRequired();
        builder.Property(h => h.SourceType).HasMaxLength(40);
        builder.Ignore(h => h.Kind);
        builder.HasOne<Company>().WithMany().HasForeignKey(h => h.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(h => h.StockItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryLotConfiguration : IEntityTypeConfiguration<InventoryLot>
{
    public void Configure(EntityTypeBuilder<InventoryLot> builder)
    {
        builder.ToTable("inventory_lots", t =>
        {
            t.HasCheckConstraint("ck_inventory_lots_qty", "qty_on_hand >= 0 and qty_received > 0 and unit_cost >= 0");
            t.HasCheckConstraint("ck_inventory_lots_status", "status in ('available', 'blocked')");
        });
        HoldingMapping.Configure(builder, "lot_number");
        builder.Property(l => l.QtyReceived).HasPrecision(18, 3);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(l => l.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.CompanyId, l.StockItemId, l.Number }).IsUnique().HasDatabaseName("ux_inventory_lots_company_item_number");
        builder.HasIndex(l => new { l.CompanyId, l.ExpiryDate }).HasFilter("qty_on_hand > 0 and expiry_date is not null").HasDatabaseName("ix_inventory_lots_company_expiry");
    }
}

internal sealed class StockBatchConfiguration : IEntityTypeConfiguration<StockBatch>
{
    public void Configure(EntityTypeBuilder<StockBatch> builder)
    {
        builder.ToTable("stock_batches", t =>
        {
            t.HasCheckConstraint("ck_stock_batches_qty", "qty_on_hand >= 0 and unit_cost >= 0");
            t.HasCheckConstraint("ck_stock_batches_prices", "selling_price >= 0 and selling_price <= mrp");
            t.HasCheckConstraint("ck_stock_batches_dates", "manufactured_on is null or expiry_date is null or expiry_date >= manufactured_on");
            t.HasCheckConstraint("ck_stock_batches_status", "status in ('available', 'blocked')");
        });
        HoldingMapping.Configure(builder, "batch_number");
        builder.Property(b => b.SellingPrice).HasPrecision(18, 2);
        builder.Property(b => b.Mrp).HasPrecision(18, 2);
        builder.HasIndex(b => new { b.CompanyId, b.StockItemId, b.Number }).IsUnique().HasDatabaseName("ux_stock_batches_company_item_number");
        builder.HasIndex(b => new { b.CompanyId, b.ExpiryDate }).HasFilter("qty_on_hand > 0 and expiry_date is not null").HasDatabaseName("ix_stock_batches_company_expiry");
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", t =>
        {
            t.HasCheckConstraint("ck_stock_movements_holding", "(inventory_lot_id is null) <> (stock_batch_id is null)");
            t.HasCheckConstraint("ck_stock_movements_qty", "qty_delta <> 0");
            t.HasCheckConstraint(
                "ck_stock_movements_source",
                "movement_source in ('opening', 'stock-in', 'adjustment', 'wastage', 'purchase', 'sale', 'production', 'return', 'issue')");
        });
        builder.ConfigureEntity();
        builder.Property(m => m.Source)
            .HasColumnName("movement_source")
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<MovementSource>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(m => m.QtyDelta).HasPrecision(18, 3);
        builder.Property(m => m.UnitCost).HasPrecision(18, 4);
        builder.Property(m => m.BalanceAfter).HasPrecision(18, 3);
        builder.Property(m => m.Reason).HasMaxLength(StockAdjustment.MaxReasonLength);
        builder.Property(m => m.SourceType).HasMaxLength(40);
        builder.Ignore(m => m.HoldingId);
        builder.HasOne<Company>().WithMany().HasForeignKey(m => m.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(m => m.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(m => m.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(m => m.StockBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.CompanyId, m.StockItemId, m.OccurredAt, m.Id }).IsDescending(false, false, true, true)
            .HasDatabaseName("ix_stock_movements_company_item_occurred");
        builder.HasIndex(m => new { m.CompanyId, m.SourceType, m.SourceId }).HasDatabaseName("ix_stock_movements_company_source_ref");
        builder.HasIndex(m => new { m.CompanyId, m.Source, m.OccurredAt, m.Id }).IsDescending(false, false, true, true)
            .HasDatabaseName("ix_stock_movements_company_source_occurred");
        // The lot and batch foreign keys get their own index from EF; the ledger is read by item, never by holding alone.
    }
}

internal sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable("stock_adjustments", t =>
        {
            t.HasCheckConstraint("ck_stock_adjustments_kind", "kind in ('adjustment', 'wastage')");
            t.HasCheckConstraint("ck_stock_adjustments_wastage_reason", "wastage_reason is null or wastage_reason in ('wastage', 'spoilage', 'misprint', 'damage')");
            t.HasCheckConstraint("ck_stock_adjustments_direction", "direction in ('add', 'reduce')");
            t.HasCheckConstraint("ck_stock_adjustments_status", "status in ('pending-approval', 'applied', 'rejected', 'failed')");
            t.HasCheckConstraint("ck_stock_adjustments_amounts", "quantity > 0 and value >= 0 and (unit_cost is null or unit_cost >= 0)");
        });
        builder.ConfigureEntity();
        builder.Property(a => a.Kind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<AdjustmentKind>(v)).IsRequired();
        builder.Property(a => a.Direction).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<AdjustmentDirection>(v)).IsRequired();
        builder.Property(a => a.Status)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<AdjustmentStatus>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(a => a.WastageReason)
            .HasConversion(new ValueConverter<WastageReason, string>(v => EnumText.ToDb(v), v => EnumText.Parse<WastageReason>(v)));
        builder.Property(a => a.Quantity).HasPrecision(18, 3);
        builder.Property(a => a.UnitCost).HasPrecision(18, 4);
        builder.Property(a => a.Value).HasPrecision(18, 2);
        builder.Property(a => a.Reason).HasMaxLength(StockAdjustment.MaxReasonLength).IsRequired();
        builder.Property(a => a.NewHolding).HasColumnType("jsonb");
        builder.Property(a => a.FailureReason).HasMaxLength(500);
        builder.HasOne<Company>().WithMany().HasForeignKey(a => a.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(a => a.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApprovalRequest>().WithMany().HasForeignKey(a => a.ApprovalRequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.CompanyId, a.Status, a.CreatedAt }).IsDescending(false, false, true)
            .HasDatabaseName("ix_stock_adjustments_company_status_created");
    }
}

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("approval_requests", t =>
        {
            t.HasCheckConstraint("ck_approval_requests_type", "request_type in ('stock-adjustment', 'stock-wastage', 'purchase-order')");
            t.HasCheckConstraint("ck_approval_requests_status", "status in ('pending', 'approved', 'rejected', 'failed')");
            t.HasCheckConstraint("ck_approval_requests_amount", "amount >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(r => r.RequestType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<ApprovalRequestType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(r => r.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ApprovalStatus>(v)).IsRequired();
        builder.Property(r => r.Amount).HasPrecision(18, 2);
        builder.Property(r => r.Note).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CompanyId, r.Status, r.RequestedAt }).IsDescending(false, false, true)
            .HasDatabaseName("ix_approval_requests_company_status_requested");
        // One open request per record: a rejected purchase order that is submitted again gets a new one.
        builder.HasIndex(r => new { r.CompanyId, r.RequestType, r.EntityId }).IsUnique().HasFilter("status = 'pending'")
            .HasDatabaseName("ux_approval_requests_company_type_entity");
    }
}

internal sealed class RawMaterialConfiguration : IEntityTypeConfiguration<RawMaterial>
{
    public void Configure(EntityTypeBuilder<RawMaterial> builder)
    {
        builder.ToTable("raw_materials", t => t.HasCheckConstraint("ck_raw_materials_price", "standard_price is null or standard_price >= 0"));
        builder.ConfigureEntity();
        builder.Property(r => r.Code).HasMaxLength(RawMaterial.MaxCodeLength).IsRequired();
        builder.Property(r => r.Name).HasMaxLength(RawMaterial.MaxNameLength).IsRequired();
        builder.Property(r => r.StandardPrice).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(r => r.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Category>().WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(r => r.DefaultSupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PackingItemConfiguration : IEntityTypeConfiguration<PackingItem>
{
    public void Configure(EntityTypeBuilder<PackingItem> builder)
    {
        builder.ToTable("packing_items", t =>
        {
            t.HasCheckConstraint("ck_packing_items_kind", "kind in ('box', 'pouch', 'bottle', 'cap', 'carton', 'other')");
            t.HasCheckConstraint("ck_packing_items_price", "price is null or price >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(p => p.Name).HasMaxLength(PackingItem.MaxNameLength).IsRequired();
        builder.Property(p => p.Kind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PackingKind>(v)).IsRequired();
        builder.Property(p => p.Price).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(p => p.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LabelConfiguration : IEntityTypeConfiguration<Label>
{
    public void Configure(EntityTypeBuilder<Label> builder)
    {
        builder.ToTable("labels", t => t.HasCheckConstraint("ck_labels_price", "price is null or price >= 0"));
        builder.ConfigureEntity();
        builder.Property(l => l.Name).HasMaxLength(Label.MaxNameLength).IsRequired();
        builder.Property(l => l.Size).HasMaxLength(Label.MaxSizeLength).IsRequired();
        builder.Property(l => l.Language).HasMaxLength(Label.MaxLanguageLength).IsRequired();
        builder.Property(l => l.Price).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(l => l.DesignFileId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PriceHistoryConfiguration : IEntityTypeConfiguration<PriceHistoryEntry>
{
    public void Configure(EntityTypeBuilder<PriceHistoryEntry> builder)
    {
        builder.ToTable("price_history", t =>
        {
            t.HasCheckConstraint("ck_price_history_source", "source in ('opening', 'stock-in', 'purchase')");
            t.HasCheckConstraint("ck_price_history_amounts", "unit_price >= 0 and quantity > 0");
        });
        builder.ConfigureEntity();
        builder.Property(p => p.Source)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<PriceSource>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(p => p.UnitPrice).HasPrecision(18, 4);
        builder.Property(p => p.Quantity).HasPrecision(18, 3);
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(p => p.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(p => p.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.CompanyId, p.StockItemId, p.EffectiveAt, p.Id }).IsDescending(false, false, true, true)
            .HasDatabaseName("ix_price_history_company_item_effective");
    }
}

internal sealed class StockAlertConfiguration : IEntityTypeConfiguration<StockAlert>
{
    public void Configure(EntityTypeBuilder<StockAlert> builder)
    {
        builder.ToTable("alerts", t => t.HasCheckConstraint("ck_alerts_kind", "kind in ('low-stock', 'expiry')"));
        builder.ConfigureEntity();
        builder.Property(a => a.Kind)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<AlertKind>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(a => a.OnHandAtRaise).HasPrecision(18, 3);
        builder.Ignore(a => a.Status);
        builder.HasOne<Company>().WithMany().HasForeignKey(a => a.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(a => a.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.CompanyId, a.Kind, a.StockItemId, a.HoldingId, a.ThresholdDays }).HasDatabaseName("ux_alerts_open")
            .IsUnique().AreNullsDistinct(false).HasFilter("resolved_at is null");
        builder.HasIndex(a => new { a.CompanyId, a.HoldingId, a.ThresholdDays }).HasDatabaseName("ux_alerts_expiry_once").IsUnique().HasFilter("kind = 'expiry'");
        builder.HasIndex(a => new { a.CompanyId, a.RaisedAt, a.Id }).HasDatabaseName("ix_alerts_company_raised").IsDescending(false, true, true);
    }
}
