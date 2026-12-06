using Kalgee.Domain.Companies;
using Kalgee.Domain.Products;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-014 (tech-spec section 3.6). The reference tables are filled by the seed migration.

internal sealed class TaxSystemConfiguration : IEntityTypeConfiguration<TaxSystem>
{
    public void Configure(EntityTypeBuilder<TaxSystem> builder)
    {
        builder.ToTable("tax_systems");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Code).HasMaxLength(TaxSystem.MaxCodeLength).IsRequired();
        builder.Property(s => s.Name).IsRequired();
        builder.Property(s => s.CountryCode).HasColumnType("character(2)").IsRequired();
        builder.Property(s => s.Currency).HasColumnType("character(3)").IsRequired();
        builder.HasIndex(s => s.Code).IsUnique().HasDatabaseName("ux_tax_systems_code");
    }
}

internal sealed class TaxRateConfiguration : IEntityTypeConfiguration<TaxRate>
{
    public void Configure(EntityTypeBuilder<TaxRate> builder)
    {
        builder.ToTable("tax_rates", t => t.HasCheckConstraint("ck_tax_rates_rate", "rate between 0 and 100"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Code).HasMaxLength(20).IsRequired();
        builder.Property(r => r.Name).IsRequired();
        builder.Property(r => r.Rate).HasPrecision(5, 2);
        builder.Property(r => r.Components).HasColumnType("jsonb").IsRequired();
        builder.HasOne<TaxSystem>().WithMany().HasForeignKey(r => r.TaxSystemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TaxSystemId, r.Code }).IsUnique().HasDatabaseName("ux_tax_rates_system_code");
    }
}

internal sealed class HsnCodeConfiguration : IEntityTypeConfiguration<HsnCode>
{
    public void Configure(EntityTypeBuilder<HsnCode> builder)
    {
        builder.ToTable("hsn_codes", t => t.HasCheckConstraint("ck_hsn_codes_code", "code ~ '^[0-9]{4,8}$'"));
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Code).HasMaxLength(8).IsRequired();
        builder.Property(h => h.Description).IsRequired();
        builder.HasOne<TaxSystem>().WithMany().HasForeignKey(h => h.TaxSystemId).OnDelete(DeleteBehavior.Restrict);
        // The operator class lets the index serve the code prefix search.
        builder.HasIndex(h => new { h.TaxSystemId, h.Code }).IsUnique().HasOperators("uuid_ops", "varchar_pattern_ops")
            .HasDatabaseName("ux_hsn_codes_system_code");
    }
}

internal sealed class CompanyTaxDefaultsConfiguration : IEntityTypeConfiguration<CompanyTaxDefaults>
{
    public void Configure(EntityTypeBuilder<CompanyTaxDefaults> builder)
    {
        builder.ToTable("company_tax_defaults", t =>
            t.HasCheckConstraint("ck_company_tax_defaults_split", "cgst_rate = sgst_rate and igst_rate = cgst_rate + sgst_rate"));
        builder.ConfigureEntity();
        // Half of the 0.25 % rate is 0.125 (OQ-31).
        builder.Property(d => d.CgstRate).HasPrecision(6, 3);
        builder.Property(d => d.SgstRate).HasPrecision(6, 3);
        builder.Property(d => d.IgstRate).HasPrecision(5, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(d => d.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxSystem>().WithMany().HasForeignKey(d => d.TaxSystemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => d.CompanyId).IsUnique().HasDatabaseName("ux_company_tax_defaults_company");
    }
}

internal sealed class TaxRateChangeConfiguration : IEntityTypeConfiguration<TaxRateChange>
{
    public void Configure(EntityTypeBuilder<TaxRateChange> builder)
    {
        builder.ToTable("tax_rate_changes", t =>
        {
            t.HasCheckConstraint("ck_tax_rate_changes_scope", "scope in ('default', 'product')");
            t.HasCheckConstraint("ck_tax_rate_changes_source", "source in ('manual', 'apply-default', 'import')");
        });
        builder.ConfigureEntity();
        builder.Property(c => c.Scope).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<TaxRateChangeScope>(v)).IsRequired();
        // The stored values are written with hyphens, as the contract names them.
        builder.Property(c => c.Source)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<TaxRateChangeSource>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(c => c.OldCgst).HasPrecision(6, 3);
        builder.Property(c => c.OldSgst).HasPrecision(6, 3);
        builder.Property(c => c.OldIgst).HasPrecision(5, 2);
        builder.Property(c => c.NewCgst).HasPrecision(6, 3);
        builder.Property(c => c.NewSgst).HasPrecision(6, 3);
        builder.Property(c => c.NewIgst).HasPrecision(5, 2);
        builder.Property(c => c.ProductsAffected).HasDefaultValue(0);
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        // NO ACTION: a product with rate changes is not deleted (TS-016 step 10).
        builder.HasOne<Product>().WithMany().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(c => new { c.CompanyId, c.ChangedAt, c.Id }).IsDescending(false, true, true)
            .HasDatabaseName("ix_tax_rate_changes_company_changed");
    }
}
