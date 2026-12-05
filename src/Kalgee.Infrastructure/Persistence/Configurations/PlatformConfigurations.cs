using Kalgee.Domain.Companies;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-011 (tech-spec section 3.5). The unique category-name index is in SchemaSql.

internal sealed class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.ToTable("announcements", t =>
        {
            t.HasCheckConstraint("ck_announcements_kind", "kind in ('announcement', 'maintenance')");
            t.HasCheckConstraint("ck_announcements_window", "ends_at is null or ends_at > starts_at");
        });
        builder.ConfigureEntity();
        builder.Property(a => a.Kind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<AnnouncementKind>(v)).IsRequired();
        builder.Property(a => a.Title).HasMaxLength(Announcement.MaxTitleLength).IsRequired();
        builder.Property(a => a.Body).HasMaxLength(Announcement.MaxBodyLength).IsRequired();
        builder.HasIndex(a => new { a.StartsAt, a.EndsAt }).HasDatabaseName("ix_announcements_window");
    }
}

internal sealed class AnnouncementDismissalConfiguration : IEntityTypeConfiguration<AnnouncementDismissal>
{
    public void Configure(EntityTypeBuilder<AnnouncementDismissal> builder)
    {
        builder.ToTable("announcement_dismissals");
        builder.ConfigureEntity();
        // Cascade: the rows go with their user (the offboarding purge deletes users), run with the owner's rights.
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Announcement>().WithMany().HasForeignKey(d => d.AnnouncementId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => new { d.UserId, d.AnnouncementId }).IsUnique().HasDatabaseName("ux_announcement_dismissals");
    }
}

internal sealed class ComplianceProfileConfiguration : IEntityTypeConfiguration<ComplianceProfile>
{
    public void Configure(EntityTypeBuilder<ComplianceProfile> builder)
    {
        builder.ToTable("compliance_profiles", t => t.HasCheckConstraint("ck_compliance_profiles_code", "code in ('food', 'packaged', 'other')"));
        builder.HasKey(p => p.Code);
        builder.Property(p => p.Code).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ComplianceProfileCode>(v));
        builder.Property(p => p.Name).HasMaxLength(80).IsRequired();
        builder.Property(p => p.Fields).HasColumnType("jsonb").IsRequired();
        builder.HasData(ComplianceProfiles.All);
    }
}

internal sealed class GlobalCategoryConfiguration : IEntityTypeConfiguration<GlobalCategory>
{
    public void Configure(EntityTypeBuilder<GlobalCategory> builder)
    {
        builder.ToTable("global_categories");
        builder.ConfigureEntity();
        builder.Property(c => c.Name).HasMaxLength(GlobalCategory.MaxNameLength).IsRequired();
        builder.Property(c => c.ProfileCode).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ComplianceProfileCode>(v)).IsRequired();
        builder.HasOne<GlobalCategory>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ComplianceProfile>().WithMany().HasForeignKey(c => c.ProfileCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OffboardingRequestConfiguration : IEntityTypeConfiguration<OffboardingRequest>
{
    public void Configure(EntityTypeBuilder<OffboardingRequest> builder)
    {
        builder.ToTable("offboarding_requests", t => t.HasCheckConstraint(
            "ck_offboarding_requests_status", "status in ('requested', 'exporting', 'exported', 'export-failed', 'deleted', 'cancelled')"));
        builder.ConfigureEntity();
        builder.Ignore(o => o.IsOpen);
        builder.Property(o => o.Reason).HasMaxLength(OffboardingRequest.MaxReasonLength).IsRequired();
        // Hyphenated, as the contract writes the statuses.
        builder.Property(o => o.Status)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<OffboardingStatus>(v.Replace('-', '_')))
            .HasMaxLength(20).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(o => o.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(o => o.CompanyId, "ux_offboarding_open").HasDatabaseName("ux_offboarding_open").IsUnique()
            .HasFilter("status not in ('deleted', 'cancelled')");
        builder.HasIndex(o => new { o.Status, o.RetentionUntil }).HasDatabaseName("ix_offboarding_status_retention");
    }
}
