using Kalgee.Application.Common;
using Kalgee.Domain.Common;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>Test-only tenant table (the real ones arrive from WB-1.1.3 on): proves filter, guard, audit, paging and idempotency.</summary>
public sealed class Widget : AuditedEntity, ITenantOwned
{
    public Widget(string name)
    {
        Name = name;
    }

    public Guid CompanyId { get; set; }

    public string Name { get; set; }
}

internal sealed class WidgetConfiguration : IEntityTypeConfiguration<Widget>
{
    public void Configure(EntityTypeBuilder<Widget> builder)
    {
        builder.ToTable("widgets");
        builder.ConfigureEntity();
        builder.Property(w => w.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(w => new { w.CompanyId, w.Name });
    }
}

/// <summary>The production context plus the test table.</summary>
public sealed class TestDbContext : AppDbContext
{
    public TestDbContext(DbContextOptions<TestDbContext> options, ITenantContext tenant)
        : base(options, tenant)
    {
    }

    public DbSet<Widget> Widgets => Set<Widget>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new WidgetConfiguration());
        base.OnModelCreating(modelBuilder);
    }
}
