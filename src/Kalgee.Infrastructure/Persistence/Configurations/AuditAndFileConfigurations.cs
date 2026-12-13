using Kalgee.Domain.Audit;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// audit_log (TS-004) and files (TS-003), tech-spec sections 3.1 and 3.2. The append-only trigger is in SchemaSql.

internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_log", t => t.HasCheckConstraint("ck_audit_log_actor_role_kind", "actor_role_kind in ('super_admin', 'company_admin', 'staff', 'system', 'anonymous')"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.ActorRoleKind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<AuditActorKind>(v));
        builder.Property(a => a.EntityType).HasMaxLength(64).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(64).IsRequired();
        builder.Property(a => a.Changes).HasColumnType("jsonb");
        builder.Property(a => a.Ip).HasColumnType("inet");
        builder.Property(a => a.TraceId).HasMaxLength(64);

        builder.HasIndex(a => new { a.CompanyId, a.OccurredAt, a.Id }).IsDescending(false, true, true).HasDatabaseName("ix_audit_log_company_occurred");
        builder.HasIndex(a => new { a.CompanyId, a.EntityType, a.EntityId, a.OccurredAt }).IsDescending(false, false, false, true).HasDatabaseName("ix_audit_log_company_entity");
        builder.HasIndex(a => new { a.ActorUserId, a.OccurredAt }).IsDescending(false, true).HasDatabaseName("ix_audit_log_actor_occurred");
        builder.HasIndex(a => new { a.ActorRoleKind, a.OccurredAt, a.Id }).IsDescending(false, true, true).HasDatabaseName("ix_audit_log_actor_kind_occurred");
    }
}

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("files", t =>
        {
            t.HasCheckConstraint("ck_files_purpose", "purpose in ('avatar', 'company-logo', 'product-image', 'label-design', 'delivery-photo', 'purchase-bill')");
            t.HasCheckConstraint("ck_files_size", "size_bytes > 0");
        });
        builder.ConfigureEntity();
        builder.Property(f => f.Purpose).HasMaxLength(32).IsRequired();
        builder.Property(f => f.ContentType).HasMaxLength(64).IsRequired();
        builder.Property(f => f.Sha256).IsRequired();
        builder.Property(f => f.StorageKey).IsRequired();
        builder.Property(f => f.OriginalName).HasMaxLength(255).IsRequired();
        builder.Property(f => f.HasRenditions).HasDefaultValue(false);
        builder.HasOne<Company>().WithMany().HasForeignKey(f => f.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => f.CompanyId).IncludeProperties(f => f.SizeBytes).HasDatabaseName("ix_files_company");
    }
}
