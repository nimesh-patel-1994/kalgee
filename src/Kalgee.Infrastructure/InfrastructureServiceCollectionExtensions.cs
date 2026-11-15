using Kalgee.Application.Common;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Infrastructure.Idempotency;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string MigrationsAssembly = "Kalgee.Migrations";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<RequestContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestContext>());

        services.AddScoped<AuditColumnsInterceptor>();
        services.AddScoped<TenantGuardInterceptor>();
        services.AddDbContext<AppDbContext>(ConfigureDbContext);

        services.Configure<IdempotencyOptions>(configuration.GetSection(IdempotencyOptions.SectionName));
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddHostedService<IdempotencyCleanupService>();
        return services;
    }

    /// <summary>Npgsql, snake_case names, the migrations assembly and the save interceptors (audit columns, then tenant guard).</summary>
    public static void ConfigureDbContext(IServiceProvider sp, DbContextOptionsBuilder options)
    {
        ArgumentNullException.ThrowIfNull(sp);
        ArgumentNullException.ThrowIfNull(options);

        var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured (set ConnectionStrings__Default).");
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditColumnsInterceptor>(), sp.GetRequiredService<TenantGuardInterceptor>());
    }
}
