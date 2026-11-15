using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Common;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.UnitTests.Tenancy;

public sealed class UnitWidget : AuditedEntity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>Model only: the guard rule runs on the change tracker, so no database connection is ever opened.</summary>
public sealed class UnitDbContext : AppDbContext
{
    public UnitDbContext(DbContextOptions<UnitDbContext> options, ITenantContext tenant)
        : base(options, tenant)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UnitWidget>().ConfigureEntity();
        base.OnModelCreating(modelBuilder);
    }
}

public sealed class TenantGuardTests : IDisposable
{
    private static readonly Guid CompanyA = Guid.NewGuid();
    private static readonly Guid CompanyB = Guid.NewGuid();

    private readonly UnitDbContext _db = new(
        new DbContextOptionsBuilder<UnitDbContext>().UseNpgsql("Host=localhost;Database=never_opened").UseSnakeCaseNamingConvention().Options,
        new RequestContext());

    public void Dispose() => _db.Dispose();

    [Fact]
    [Trait("Scenario", "BE-T-007")]
    public void Apply_AddedEntityWithOtherCompanyId_SetsTenantCompany()
    {
        var widget = new UnitWidget { CompanyId = CompanyB, Name = "w" };
        _db.Add(widget);

        TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext { CompanyId = CompanyA });

        Assert.Equal(CompanyA, widget.CompanyId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-007")]
    public void Apply_AddedEntityWithoutTenant_Throws()
    {
        _db.Add(new UnitWidget { Name = "w" });

        Assert.Throws<TenantContextMissingException>(() => TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext()));
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public void Apply_ModifiedEntityOfOtherCompany_Throws()
    {
        var widget = new UnitWidget { CompanyId = CompanyB, Name = "w" };
        _db.Attach(widget);
        widget.Name = "changed";

        Assert.Throws<CrossTenantWriteException>(() => TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext { CompanyId = CompanyA }));
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public void Apply_DeletedEntityOfOtherCompany_Throws()
    {
        var widget = new UnitWidget { CompanyId = CompanyB, Name = "w" };
        _db.Attach(widget);
        _db.Remove(widget);

        Assert.Throws<CrossTenantWriteException>(() => TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext { CompanyId = CompanyA }));
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public void Apply_CompanyIdChangedOnOwnEntity_Throws()
    {
        var widget = new UnitWidget { CompanyId = CompanyA, Name = "w" };
        _db.Attach(widget);
        widget.CompanyId = CompanyB;

        Assert.Throws<CrossTenantWriteException>(() => TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext { CompanyId = CompanyA }));
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public void Apply_ModifiedEntityOfOwnCompany_Passes()
    {
        var widget = new UnitWidget { CompanyId = CompanyA, Name = "w" };
        _db.Attach(widget);
        widget.Name = "changed";

        TenantGuardInterceptor.Apply(_db.ChangeTracker, new RequestContext { CompanyId = CompanyA });

        Assert.Equal(CompanyA, widget.CompanyId);
    }
}
