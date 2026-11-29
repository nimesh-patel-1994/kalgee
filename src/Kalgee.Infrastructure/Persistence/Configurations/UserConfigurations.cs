using Kalgee.Domain.Access;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-002 (tech-spec sections 3.1 and 3.2). Status columns are text with a CHECK (SD-104).

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint("ck_users_role_kind", "role_kind in ('super_admin', 'company_admin', 'staff')");
            t.HasCheckConstraint("ck_users_status", "status in ('invited', 'active', 'inactive')");
            t.HasCheckConstraint("ck_users_super_admin_has_no_company", "(role_kind = 'super_admin') = (company_id is null)");
            t.HasCheckConstraint("ck_users_company_admin_has_admin_role", "role_kind <> 'company_admin' or admin_role_id is not null");
        });
        builder.ConfigureEntity();
        builder.HasOne<Company>().WithMany().HasForeignKey(u => u.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(u => u.RoleKind).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<RoleKind>(v)).IsRequired();
        builder.Property(u => u.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<UserStatus>(v)).IsRequired();
        builder.Property(u => u.FullName).HasMaxLength(120).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(EmailAddress.MaxLength).IsRequired();
        builder.Property(u => u.Mobile).HasMaxLength(16);
        builder.Property(u => u.FailedLoginCount).HasDefaultValue(0);
        builder.HasOne<AdminRole>().WithMany().HasForeignKey(u => u.AdminRoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(u => u.PhotoFileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("ux_users_email");
        builder.HasIndex(u => u.Mobile).IsUnique().HasFilter("mobile is not null").HasDatabaseName("ux_users_mobile");
        builder.HasIndex(u => u.CompanyId).IsUnique().HasFilter("role_kind = 'company_admin'").HasDatabaseName("ux_users_company_admin");
        builder.HasIndex(u => new { u.CompanyId, u.RoleKind, u.Status, u.FullName }).HasDatabaseName("ix_users_company_kind_status_name");
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions", t =>
        {
            t.HasCheckConstraint("ck_user_sessions_platform", "platform in ('web', 'android', 'ios')");
            t.HasCheckConstraint("ck_user_sessions_push_provider", "push_provider in ('fcm', 'apns')");
        });
        builder.ConfigureEntity();
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.ImpersonatedCompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(s => s.DeviceName).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Platform).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<DevicePlatform>(v)).IsRequired();
        builder.Property(s => s.AppVersion).HasMaxLength(32);
        builder.Property(s => s.UserAgent).HasMaxLength(512);
        builder.Property(s => s.IpAddress).HasColumnType("inet");
        builder.Property(s => s.PushToken).HasMaxLength(4096);
        builder.Property(s => s.PushProvider).HasConversion(new ValueConverter<PushProvider, string>(v => EnumText.ToDb(v), v => EnumText.Parse<PushProvider>(v)));

        builder.HasIndex(s => new { s.UserId, s.LastActivityAt }).IsDescending(false, true).HasFilter("revoked_at is null").HasDatabaseName("ix_user_sessions_user_active");
        builder.HasIndex(s => s.RefreshTokenHash).IsUnique().HasFilter("refresh_token_hash is not null").HasDatabaseName("ux_user_sessions_refresh_hash");
        builder.HasIndex(s => s.PreviousRefreshTokenHash).HasFilter("previous_refresh_token_hash is not null").HasDatabaseName("ix_user_sessions_previous_hash");
        builder.HasIndex(s => s.PushToken).IsUnique().HasFilter("push_token is not null and revoked_at is null").HasDatabaseName("ux_user_sessions_push_token");
    }
}

internal sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("password_reset_tokens", t => t.HasCheckConstraint("ck_password_reset_tokens_purpose", "purpose in ('reset', 'invite')"));
        builder.ConfigureEntity();
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(t => t.Purpose).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PasswordTokenPurpose>(v)).IsRequired();
        builder.Property(t => t.TokenHash).IsRequired();
        builder.Property(t => t.RequestedIp).HasColumnType("inet");

        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ux_password_reset_tokens_hash");
        builder.HasIndex(t => t.UserId).HasFilter("used_at is null").HasDatabaseName("ix_password_reset_tokens_user_open");
    }
}

/// <summary>Enum members stored as snake_case text (<c>CompanyAdmin</c> is <c>company_admin</c>), matching the CHECK constraints.</summary>
internal static class EnumText
{
    public static string ToDb<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    public static TEnum Parse<TEnum>(string value)
        where TEnum : struct, Enum =>
        Enum.Parse<TEnum>(value.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true);
}
