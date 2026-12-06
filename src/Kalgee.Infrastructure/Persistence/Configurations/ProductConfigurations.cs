using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-016 (tech-spec section 3.7). The expression indexes (SKU and name without regard to case) are in SchemaSql.

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
        {
            t.HasCheckConstraint("ck_products_category", "(category_id is not null) <> (global_category_id is not null)");
            t.HasCheckConstraint(
                "ck_products_prices",
                "mrp >= 0 and selling_price >= 0 and selling_price <= mrp and (cost_price is null or cost_price >= 0) "
                + "and (wholesale_price is null or (wholesale_price >= 0 and wholesale_price <= mrp))");
            t.HasCheckConstraint("ck_products_hsn", $"hsn_code ~ '{ProductRules.HsnPatternSql}'");
            t.HasCheckConstraint("ck_products_tax_type", "tax_type in ('taxable', 'nil-rated', 'exempt', 'zero-rated')");
            t.HasCheckConstraint("ck_products_rates", "cgst_rate = sgst_rate and igst_rate = cgst_rate + sgst_rate");
        });
        builder.ConfigureEntity();
        builder.Property(p => p.Name).HasMaxLength(Product.MaxNameLength).IsRequired();
        builder.Property(p => p.Sku).HasMaxLength(Product.MaxSkuLength).IsRequired();
        builder.Property(p => p.Barcode).HasMaxLength(Product.MaxBarcodeLength);
        builder.Property(p => p.Description).HasMaxLength(Product.MaxDescriptionLength);
        builder.Property(p => p.HsnCode).HasMaxLength(8).IsRequired();
        builder.Property(p => p.CostPrice).HasPrecision(18, 2);
        builder.Property(p => p.Mrp).HasPrecision(18, 2);
        builder.Property(p => p.SellingPrice).HasPrecision(18, 2);
        builder.Property(p => p.WholesalePrice).HasPrecision(18, 2);
        // The stored values are written with hyphens, as the contract names them.
        builder.Property(p => p.TaxType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<TaxType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(p => p.CgstRate).HasPrecision(6, 3);
        builder.Property(p => p.SgstRate).HasPrecision(6, 3);
        builder.Property(p => p.IgstRate).HasPrecision(5, 2);
        builder.Ignore(p => p.Rates);
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GlobalCategory>().WithMany().HasForeignKey(p => p.GlobalCategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Brand>().WithMany().HasForeignKey(p => p.BrandId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(p => p.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.CompanyId, p.Barcode }).IsUnique().HasFilter("barcode is not null").HasDatabaseName("ux_products_company_barcode");
        builder.HasIndex(p => new { p.CompanyId, p.CategoryId }).HasFilter("category_id is not null").HasDatabaseName("ix_products_company_category");
        // company_id is not first: the platform delete of a global category checks the foreign key through it.
        builder.HasIndex(p => p.GlobalCategoryId).HasFilter("global_category_id is not null").HasDatabaseName("ix_products_global_category");
        builder.HasIndex(p => new { p.CompanyId, p.BrandId }).HasFilter("brand_id is not null").HasDatabaseName("ix_products_company_brand");
        builder.HasIndex(p => new { p.CompanyId, p.UnitId }).HasDatabaseName("ix_products_company_unit");
        builder.HasIndex(p => p.CompanyId).HasFilter("tax_on_default").HasDatabaseName("ix_products_company_tax_on_default");
    }
}

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.ToTable("product_images", t => t.HasCheckConstraint("ck_product_images_sort", "sort_order between 0 and 7"));
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.SortOrder).HasColumnType("smallint");
        builder.HasOne<Company>().WithMany().HasForeignKey(i => i.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(i => i.FileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.CompanyId, i.FileId }).IsUnique().HasDatabaseName("ux_product_images_company_file");
        builder.HasIndex(i => new { i.ProductId, i.SortOrder }).HasDatabaseName("ix_product_images_product_sort");
    }
}

internal sealed class ProductComplianceConfiguration : IEntityTypeConfiguration<ProductCompliance>
{
    public void Configure(EntityTypeBuilder<ProductCompliance> builder)
    {
        builder.ToTable("product_compliance", t => t.HasCheckConstraint("ck_product_compliance_profile", "profile_code in ('food', 'packaged', 'other')"));
        builder.ConfigureEntity();
        builder.Property(c => c.Id).HasColumnName("product_id");
        builder.Property(c => c.ProfileCode).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ComplianceProfileCode>(v)).IsRequired();
        builder.Property(c => c.Values).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithOne().HasForeignKey<ProductCompliance>(c => c.Id).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> builder)
    {
        builder.ToTable("stock_items", t =>
        {
            t.HasCheckConstraint("ck_stock_items_type", "item_type in ('finished-good', 'raw-material', 'packing', 'label')");
            t.HasCheckConstraint("ck_stock_items_holding", "holding_kind in ('batch', 'lot')");
            t.HasCheckConstraint("ck_stock_items_qty", "on_hand_qty >= 0 and min_stock_qty >= 0 and reorder_qty >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(s => s.ItemType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<StockItemType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(s => s.HoldingKind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<HoldingKind>(v)).IsRequired();
        builder.Property(s => s.OnHandQty).HasPrecision(18, 3);
        builder.Property(s => s.MinStockQty).HasPrecision(18, 3).HasDefaultValue(0m);
        builder.Property(s => s.ReorderQty).HasPrecision(18, 3).HasDefaultValue(0m);
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(s => s.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.CompanyId, s.ItemType, s.RefId }).IsUnique().HasDatabaseName("ux_stock_items_company_type_ref");
        builder.HasIndex(s => new { s.CompanyId, s.UnitId }).HasDatabaseName("ix_stock_items_company_unit");
        builder.HasIndex(s => s.CompanyId).HasFilter("min_stock_qty > 0 and on_hand_qty < min_stock_qty").HasDatabaseName("ix_stock_items_company_below_min");
    }
}
