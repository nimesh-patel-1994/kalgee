using Kalgee.Application.Common;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Kalgee.Migrations;

/// <summary>
/// Used by <c>dotnet ef</c> (migrations add / database update). The connection string comes from the environment
/// (<c>ConnectionStrings__Default</c>, set by start.cmd from .env); nothing secret is kept in code.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=kalgee_design_time"; // only for 'migrations add', which does not connect
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(InfrastructureServiceCollectionExtensions.MigrationsAssembly))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, new RequestContext());
    }
}
