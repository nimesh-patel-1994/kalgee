using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Masters;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-012 and TS-013 (tech-spec section 3.6). The unique unit-code index is in SchemaSql.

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
        builder.Property(s => s.IdleTimeoutMinutes).HasColumnType("smallint");
        builder.Property(s => s.RmcPriceBasis)
            .HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<RmcPriceBasis>(v)).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.CompanyId).IsUnique().HasDatabaseName("ux_company_settings_company");
    }
}
