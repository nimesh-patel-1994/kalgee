using Kalgee.Domain.Companies;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-009 (tech-spec section 3.5).

internal static class NotificationTypeText
{
    public const string Check = "type in ('subscription-expiring', 'subscription-expired', 'payment-received', 'approval-requested', 'approval-decided', 'stock-alerts')";

    public static string ToDb(NotificationType value) => EnumText.ToDb(value).Replace('_', '-');

    public static NotificationType Parse(string value) => EnumText.Parse<NotificationType>(value.Replace("-", string.Empty, StringComparison.Ordinal));
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", t => t.HasCheckConstraint("ck_notifications_type", NotificationTypeText.Check));
        builder.ConfigureEntity();
        builder.Property(n => n.Type).HasConversion(v => NotificationTypeText.ToDb(v), v => NotificationTypeText.Parse(v)).IsRequired();
        builder.Property(n => n.Title).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Body).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.Link).HasMaxLength(300);
        builder.Property(n => n.DedupeKey).HasMaxLength(100);
        builder.HasOne<Company>().WithMany().HasForeignKey(n => n.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Restrict);

        // Named indexes, because two of them start with the same columns.
        builder.HasIndex(n => new { n.CompanyId, n.UserId, n.CreatedAt }, "ix_notifications_user_created")
            .HasDatabaseName("ix_notifications_user_created").IsDescending(false, false, true);
        builder.HasIndex(n => new { n.CompanyId, n.UserId }, "ix_notifications_user_unread")
            .HasDatabaseName("ix_notifications_user_unread").HasFilter("read_at is null");
        builder.HasIndex(n => new { n.UserId, n.DedupeKey }, "ux_notifications_dedupe")
            .HasDatabaseName("ux_notifications_dedupe").IsUnique().HasFilter("dedupe_key is not null");
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", t => t.HasCheckConstraint("ck_notification_preferences_type", NotificationTypeText.Check));
        builder.ConfigureEntity();
        builder.Property(p => p.Type).HasConversion(v => NotificationTypeText.ToDb(v), v => NotificationTypeText.Parse(v)).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.CompanyId, p.UserId, p.Type }).IsUnique().HasDatabaseName("ux_notification_preferences");
    }
}
