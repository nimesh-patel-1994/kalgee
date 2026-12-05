using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public const string StatusValues = "('trial', 'active', 'expired', 'suspended')";

    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies", t =>
        {
            t.HasCheckConstraint("ck_companies_status", "status in " + StatusValues);
            t.HasCheckConstraint("ck_companies_pincode", "pincode ~ '^[1-9][0-9]{5}$'");
            t.HasCheckConstraint("ck_companies_fy_start_month", "fy_start_month between 1 and 12");
        });
        builder.ConfigureEntity();
        builder.Ignore(c => c.Profile);
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Gstin).HasMaxLength(Gstin.Length).IsRequired();
        builder.Property(c => c.Pan).HasMaxLength(Pan.Length).IsRequired();
        builder.Property(c => c.StateCode).HasColumnType("character(2)").IsRequired();
        builder.Property(c => c.AddressLine1).IsRequired();
        builder.Property(c => c.City).IsRequired();
        builder.Property(c => c.Pincode).HasMaxLength(6).IsRequired();
        builder.Property(c => c.ContactEmail).IsRequired();
        builder.Property(c => c.ContactPhone).HasMaxLength(16).IsRequired();
        builder.Property(c => c.Currency).HasColumnType("character(3)").HasDefaultValue(CompanyProfile.DefaultCurrency).IsRequired();
        builder.Property(c => c.Timezone).HasDefaultValue(CompanyProfile.DefaultTimezone).IsRequired();
        builder.Property(c => c.FyStartMonth).HasColumnType("smallint").HasDefaultValue(CompanyProfile.DefaultFyStartMonth).HasSentinel(0);
        builder.Property(c => c.PermissionsVersion).HasDefaultValue(0);
        // The default is Trial, which is also the first enum member, so every value is sent as it is.
        builder.Property(c => c.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<CompanyStatus>(v)).HasMaxLength(20).IsRequired();
        builder.HasOne<GstState>().WithMany().HasForeignKey(c => c.StateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(c => c.LogoFileId).OnDelete(DeleteBehavior.Restrict);

        // Over all rows, soft-deleted ones included: a number belongs to one company until offboarding
        // deletes it (TS-005 step 3).
        builder.HasIndex(c => c.Gstin).IsUnique().HasFilter("purged_at is null").HasDatabaseName("ux_companies_gstin");
        builder.HasIndex(c => c.Pan).IsUnique().HasFilter("purged_at is null").HasDatabaseName("ux_companies_pan");
        builder.HasIndex(c => new { c.Status, c.Name }).HasFilter("deleted_at is null").HasDatabaseName("ix_companies_status_name");
    }
}

internal sealed class CompanyStatusChangeConfiguration : IEntityTypeConfiguration<CompanyStatusChange>
{
    public void Configure(EntityTypeBuilder<CompanyStatusChange> builder)
    {
        builder.ToTable("company_status_history", t =>
        {
            t.HasCheckConstraint("ck_company_status_history_from", "from_status in " + CompanyConfiguration.StatusValues);
            t.HasCheckConstraint("ck_company_status_history_to", "to_status in " + CompanyConfiguration.StatusValues);
            t.HasCheckConstraint("ck_company_status_history_source", "source in ('manual', 'subscription', 'offboarding')");
        });
        builder.ConfigureEntity();
        builder.Property(h => h.FromStatus).HasConversion(v => EnumText.ToDb(v!.Value), v => EnumText.Parse<CompanyStatus>(v));
        builder.Property(h => h.ToStatus).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<CompanyStatus>(v)).IsRequired();
        builder.Property(h => h.Reason).HasMaxLength(CompanyStatusChange.MaxReasonLength).IsRequired();
        // Manual is the default and also the first enum member, so every value is sent as it is.
        builder.Property(h => h.Source).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<StatusChangeSource>(v))
            .HasDefaultValue(StatusChangeSource.Manual).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(h => h.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.CompanyId, h.ChangedAt }).IsDescending(false, true).HasDatabaseName("ix_company_status_history_company_changed");
    }
}

internal sealed class GstStateConfiguration : IEntityTypeConfiguration<GstState>
{
    public void Configure(EntityTypeBuilder<GstState> builder)
    {
        builder.ToTable("gst_states");
        builder.HasKey(s => s.Code);
        builder.Property(s => s.Code).HasColumnType("character(2)");
        builder.Property(s => s.Name).IsRequired();
        builder.HasData(GstStates.All);
    }
}
