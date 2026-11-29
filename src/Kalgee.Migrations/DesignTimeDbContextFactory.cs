using Kalgee.Application.Common;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Kalgee.Migrations;

/// <summary>
/// Used by <c>dotnet ef</c> (migrations add / database update). Migrations run as the database owner: the connection string comes
/// from <c>ConnectionStrings__Migrations</c> (set by start.cmd and CI), never from the application's; nothing secret is kept in code.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Migrations");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings__Migrations to the database owner's connection string (see .env.example). 'migrations add' does not connect to it.");
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(InfrastructureServiceCollectionExtensions.MigrationsAssembly))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, new RequestContext());
    }
}
