using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-012 and TS-013 (tech-spec section 3.6). The unique expression indexes are in SchemaSql.

internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("units", t => t.HasCheckConstraint("ck_units_decimals", "decimals between 0 and 3"));
        builder.ConfigureEntity();
        builder.Property(u => u.Code).HasMaxLength(Unit.MaxCodeLength).IsRequired();
        builder.Property(u => u.Name).HasMaxLength(Unit.MaxNameLength).IsRequired();
        builder.Property(u => u.Decimals).HasColumnType("smallint");
        builder.HasOne<Company>().WithMany().HasForeignKey(u => u.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitConversionConfiguration : IEntityTypeConfiguration<UnitConversion>
{
    public void Configure(EntityTypeBuilder<UnitConversion> builder)
    {
        builder.ToTable("unit_conversions", t =>
        {
            t.HasCheckConstraint("ck_unit_conversions_factor", "factor > 0 and factor <= 1000000");
            t.HasCheckConstraint("ck_unit_conversions_units", "from_unit_id <> to_unit_id");
        });
        builder.ConfigureEntity();
        builder.Property(c => c.Factor).HasPrecision(18, UnitConversion.FactorDecimals);
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(c => c.FromUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(c => c.ToUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.CompanyId, c.FromUnitId }).IsUnique().HasDatabaseName("ux_unit_conversions_company_from");
        builder.HasIndex(c => new { c.CompanyId, c.ToUnitId }).HasDatabaseName("ix_unit_conversions_company_to");
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", t =>
        {
            t.HasCheckConstraint("ck_categories_parent", "not (parent_id is not null and global_parent_id is not null)");
            t.HasCheckConstraint("ck_categories_profile", "profile_code in ('food', 'packaged', 'other')");
        });
        builder.ConfigureEntity();
        builder.Property(c => c.Name).HasMaxLength(Category.MaxNameLength).IsRequired();
        builder.Property(c => c.ProfileCode).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ComplianceProfileCode>(v)).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        // NO ACTION, not RESTRICT: the offboarding purge removes parents and children in one statement.
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<GlobalCategory>().WithMany().HasForeignKey(c => c.GlobalParentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(c => new { c.CompanyId, c.ParentId }).HasFilter("parent_id is not null").HasDatabaseName("ix_categories_company_parent");
        // company_id is not first: the platform delete of a global category checks the foreign key through it.
        builder.HasIndex(c => c.GlobalParentId).HasFilter("global_parent_id is not null").HasDatabaseName("ix_categories_global_parent");
    }
}

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.ToTable("brands");
        builder.ConfigureEntity();
        builder.Property(b => b.Name).HasMaxLength(Brand.MaxNameLength).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(b => b.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers", t =>
        {
            t.HasCheckConstraint("ck_suppliers_pincode", "pincode ~ '^[1-9][0-9]{5}$'");
            t.HasCheckConstraint("ck_suppliers_payment_terms", "payment_terms_days between 0 and 365");
        });
        builder.ConfigureEntity();
        builder.Property(s => s.Name).HasMaxLength(Supplier.MaxNameLength).IsRequired();
        builder.Property(s => s.ContactPerson).HasMaxLength(Supplier.MaxContactPersonLength);
        builder.Property(s => s.Phone).HasMaxLength(Supplier.MaxPhoneLength);
        builder.Property(s => s.Email).HasMaxLength(Supplier.MaxEmailLength);
        builder.Property(s => s.AddressLine1).HasMaxLength(Supplier.MaxAddressLineLength);
        builder.Property(s => s.AddressLine2).HasMaxLength(Supplier.MaxAddressLineLength);
        builder.Property(s => s.City).HasMaxLength(Supplier.MaxCityLength);
        builder.Property(s => s.Pincode).HasMaxLength(6);
        builder.Property(s => s.StateCode).HasColumnType("character(2)").IsRequired();
        builder.Property(s => s.Gstin).HasMaxLength(Gstin.Length);
        builder.Property(s => s.PaymentTermsDays).HasColumnType("smallint");
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(s => s.StateCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MasterConfigurationEntryConfiguration : IEntityTypeConfiguration<MasterConfigurationEntry>
{
    public void Configure(EntityTypeBuilder<MasterConfigurationEntry> builder)
    {
        var codes = FeatureCatalogue.All.Where(f => f.Editable).Select(f => $"'{MasterConfigurationEntry.CodeOf(f.Code)}'");
        builder.ToTable("master_configuration", t => t.HasCheckConstraint(
            "ck_master_configuration_feature", $"feature_code in ({string.Join(", ", codes)})"));
        builder.ConfigureEntity();
        builder.Property(e => e.FeatureCode)
            .HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<FeatureCode>(v)).IsRequired();
        builder.Property(e => e.Settings).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.CompanyId, e.FeatureCode }).IsUnique().HasDatabaseName("ux_master_configuration_company_feature");
    }
}

internal sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> builder)
    {
        builder.ToTable("company_settings", t =>
        {
            t.HasCheckConstraint("ck_company_settings_fssai", "fssai_licence_number ~ '^[0-9]{14}$'");
            t.HasCheckConstraint("ck_company_settings_ifsc", "bank_ifsc ~ '^[A-Z]{4}0[A-Z0-9]{6}$'");
            t.HasCheckConstraint("ck_company_settings_template", "invoice_template in ('standard', 'thermal')");
            t.HasCheckConstraint("ck_company_settings_prefix", "invoice_prefix ~ '^[A-Z0-9]{1,5}$'");
            t.HasCheckConstraint("ck_company_settings_alert_days", "cardinality(expiry_alert_days) between 1 and 3");
            t.HasCheckConstraint("ck_company_settings_approval", "approval_value >= 0");
            t.HasCheckConstraint("ck_company_settings_idle", "idle_timeout_minutes between 5 and 240");
            t.HasCheckConstraint("ck_company_settings_rmc", "rmc_price_basis in ('latest', 'average', 'batch_actual')");
        });
        builder.ConfigureEntity();
        builder.Property(s => s.FssaiLicenceNumber).HasMaxLength(14);
        builder.Property(s => s.BankName).HasMaxLength(CompanySettings.MaxBankNameLength);
        builder.Property(s => s.BankBranch).HasMaxLength(CompanySettings.MaxBankNameLength);
        builder.Property(s => s.BankIfsc).HasMaxLength(11);
        builder.Property(s => s.BankAccountHolder).HasMaxLength(CompanySettings.MaxHolderLength);
        builder.Property(s => s.InvoiceTemplate)
            .HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<InvoiceTemplate>(v)).IsRequired();
        builder.Property(s => s.InvoicePrefix).HasMaxLength(CompanySettings.MaxPrefixLength).IsRequired();
        builder.Property(s => s.ExpiryAlertDays).HasColumnType("smallint[]").IsRequired();
        builder.Property(s => s.ApprovalValue).HasPrecision(18, 2);
        builder.Property(s => s.PoApprovalValue).HasPrecision(18, 2);
        builder.ToTable(t => t.HasCheckConstraint("ck_company_settings_po_approval_value", "po_approval_value >= 0"));
        builder.Property(s => s.IdleTimeoutMinutes).HasColumnType("smallint");
        builder.Property(s => s.InvoiceTerms).HasMaxLength(CompanySettings.MaxTermsLength);
        builder.Property(s => s.UpiId).HasMaxLength(CompanySettings.MaxUpiIdLength);
        builder.Property(s => s.PrintBankOnInvoice).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(s => s.RmcPriceBasis)
            .HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<RmcPriceBasis>(v)).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.CompanyId).IsUnique().HasDatabaseName("ux_company_settings_company");
    }
}
