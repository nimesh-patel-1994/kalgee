using Kalgee.Domain.Companies;
using Kalgee.Domain.Importing;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-015 (tech-spec section 3.6).

internal sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> builder)
    {
        builder.ToTable("import_jobs", t =>
        {
            t.HasCheckConstraint("ck_import_jobs_entity", "entity in ('categories', 'brands', 'units', 'suppliers', 'products')");
            t.HasCheckConstraint("ck_import_jobs_format", "format in ('xlsx', 'csv')");
            t.HasCheckConstraint("ck_import_jobs_status", "status in ('validating', 'previewed', 'confirming', 'completed', 'failed')");
        });
        builder.ConfigureEntity();
        builder.Property(j => j.Entity).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ImportEntity>(v)).IsRequired();
        builder.Property(j => j.Format).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ImportFormat>(v)).IsRequired();
        builder.Property(j => j.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ImportJobStatus>(v)).IsRequired();
        builder.Property(j => j.FileName).HasMaxLength(ImportJob.MaxFileNameLength).IsRequired();
        builder.Property(j => j.FileSha256).IsRequired();
        builder.Property(j => j.TotalRows).HasDefaultValue(0);
        builder.Property(j => j.ValidRows).HasDefaultValue(0);
        builder.Property(j => j.InvalidRows).HasDefaultValue(0);
        builder.Property(j => j.ImportedRows).HasDefaultValue(0);
        builder.Property(j => j.CreatedCount).HasDefaultValue(0);
        builder.Property(j => j.UpdatedCount).HasDefaultValue(0);
        builder.Property(j => j.UnchangedCount).HasDefaultValue(0);
        builder.Property(j => j.ConfirmedViaImpersonation).HasDefaultValue(false);
        builder.Ignore(j => j.IsRunning);
        builder.HasOne<Company>().WithMany().HasForeignKey(j => j.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(j => new { j.CompanyId, j.CreatedAt }).IsDescending(false, true).HasDatabaseName("ix_import_jobs_company_created");
        // The two indexes below serve platform queries of the worker and the clean-up: company_id is deliberately not first.
        builder.HasIndex(j => j.UpdatedAt).HasFilter("status in ('validating', 'confirming')").HasDatabaseName("ix_import_jobs_running");
        builder.HasIndex(j => j.CreatedAt).HasDatabaseName("ix_import_jobs_created");
    }
}

internal sealed class ImportRowConfiguration : IEntityTypeConfiguration<ImportRow>
{
    public void Configure(EntityTypeBuilder<ImportRow> builder)
    {
        builder.ToTable("import_rows", t =>
        {
            t.HasCheckConstraint("ck_import_rows_status", "status in ('pending', 'valid', 'invalid', 'imported', 'skipped')");
            t.HasCheckConstraint("ck_import_rows_action", "action in ('create', 'update', 'unchanged')");
        });
        builder.ConfigureEntity();
        builder.Property(r => r.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ImportRowStatus>(v)).IsRequired();
        builder.Property(r => r.Action).HasConversion(v => EnumText.ToDb(v!.Value), v => EnumText.Parse<ImportRowAction>(v));
        builder.Property(r => r.Values).HasColumnType("jsonb").IsRequired();
        builder.Property(r => r.Errors).HasColumnType("jsonb");
        builder.HasOne<ImportJob>().WithMany().HasForeignKey(r => r.ImportJobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.ImportJobId, r.RowNumber }).IsUnique().HasDatabaseName("ux_import_rows_job_row");
        builder.HasIndex(r => new { r.ImportJobId, r.Status, r.RowNumber }).HasDatabaseName("ix_import_rows_job_status_row");
        builder.HasIndex(r => new { r.ImportJobId, r.NaturalKey }).HasDatabaseName("ix_import_rows_job_key");
    }
}
