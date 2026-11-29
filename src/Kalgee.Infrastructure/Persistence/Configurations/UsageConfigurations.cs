using Kalgee.Domain.Companies;
using Kalgee.Domain.Usage;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Table and index of TS-009 (tech-spec section 3.5).

internal sealed class UsageCounterConfiguration : IEntityTypeConfiguration<UsageCounter>
{
    public void Configure(EntityTypeBuilder<UsageCounter> builder)
    {
        builder.ToTable("usage_counters", t => t.HasCheckConstraint("ck_usage_counters_value", "value >= 0"));
        builder.ConfigureEntity();
        builder.Property(c => c.Metric).HasMaxLength(40).IsRequired();
        builder.Property(c => c.Period).HasColumnType("character(7)").IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.CompanyId, c.Metric, c.Period }).IsUnique().HasDatabaseName("ux_usage_counters");
    }
}
