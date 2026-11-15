using Kalgee.Infrastructure.Idempotency;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.ToTable("idempotency_keys", t => t.HasCheckConstraint("ck_idempotency_keys_status", "status in ('in_progress', 'completed')"));
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.Method).HasMaxLength(8).IsRequired();
        builder.Property(k => k.Route).IsRequired();
        builder.Property(k => k.RequestHash).IsRequired();
        builder.Property(k => k.Status).HasMaxLength(20).IsRequired();
        builder.Property(k => k.ResponseBody).HasColumnType("jsonb");
        builder.HasIndex(k => new { k.UserId, k.Key }).IsUnique().HasDatabaseName("ux_idempotency_keys_user_key");
        builder.HasIndex(k => k.ExpiresAt).HasDatabaseName("ix_idempotency_keys_expires");
    }
}
