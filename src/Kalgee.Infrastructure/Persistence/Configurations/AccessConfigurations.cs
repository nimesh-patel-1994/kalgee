using Kalgee.Domain.Access;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-003 (tech-spec sections 3.1 and 3.2). The unique role-name indexes are in SchemaSql.

internal static class AccessSeed
{
    public const string ActionCheck = "action in ('view', 'create', 'edit', 'delete', 'export')";

    /// <summary>Fixed, so the seeded rows do not change between migrations.</summary>
    public static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
}

internal sealed class ModuleConfiguration : IEntityTypeConfiguration<AppModule>
{
    public void Configure(EntityTypeBuilder<AppModule> builder)
    {
        builder.ToTable("modules");
        builder.HasKey(m => m.Code);
        builder.Property(m => m.Code).HasMaxLength(64);
        builder.Property(m => m.Name).IsRequired();
        builder.Property(m => m.AllowedActions).IsRequired();
        builder.HasData(ModuleCatalogue.All);
    }
}

internal sealed class AdminRoleConfiguration : IEntityTypeConfiguration<AdminRole>
{
    public void Configure(EntityTypeBuilder<AdminRole> builder)
    {
        builder.ToTable("admin_roles");
        builder.ConfigureEntity();
        builder.Property(r => r.Name).HasMaxLength(Role.MaxNameLength).IsRequired();
        builder.Property(r => r.IsSystem).HasDefaultValue(false);
        builder.HasData(new
        {
            Id = AdminRole.FullAccessId,
            Name = AdminRole.FullAccessName,
            IsSystem = true,
            CreatedAt = AccessSeed.At,
            UpdatedAt = AccessSeed.At,
        });
    }
}

internal sealed class AdminRolePermissionConfiguration : IEntityTypeConfiguration<AdminRolePermission>
{
    public void Configure(EntityTypeBuilder<AdminRolePermission> builder)
    {
        builder.ToTable("admin_role_permissions", t => t.HasCheckConstraint("ck_admin_role_permissions_action", AccessSeed.ActionCheck));
        builder.HasKey(p => new { p.AdminRoleId, p.ModuleCode, p.Action });
        builder.Property(p => p.ModuleCode).HasMaxLength(64);
        builder.Property(p => p.Action).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PermissionAction>(v));
        builder.HasOne<AdminRole>().WithMany().HasForeignKey(p => p.AdminRoleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppModule>().WithMany().HasForeignKey(p => p.ModuleCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasData(ModuleCatalogue.Everything.Grants.Select(g => new
        {
            AdminRoleId = AdminRole.FullAccessId,
            ModuleCode = g.Module,
            g.Action,
            CreatedAt = AccessSeed.At,
            UpdatedAt = AccessSeed.At,
        }));
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.ConfigureEntity();
        builder.Property(r => r.Name).HasMaxLength(Role.MaxNameLength).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

// shortcut(BE-011): the keys to roles and users are not composite with company_id, so only the application keeps a link inside
// one company; upgrade to composite foreign keys with the database-level tenant isolation work.
internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", t => t.HasCheckConstraint("ck_role_permissions_action", AccessSeed.ActionCheck));
        builder.HasKey(p => new { p.CompanyId, p.RoleId, p.ModuleCode, p.Action });
        builder.Property(p => p.ModuleCode).HasMaxLength(64);
        builder.Property(p => p.Action).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PermissionAction>(v));
        builder.HasOne<Role>().WithMany().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AppModule>().WithMany().HasForeignKey(p => p.ModuleCode).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(r => new { r.CompanyId, r.UserId, r.RoleId });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        // A role that is still assigned cannot be deleted.
        builder.HasOne<Role>().WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CompanyId, r.RoleId }).HasDatabaseName("ix_user_roles_company_role");
    }
}
