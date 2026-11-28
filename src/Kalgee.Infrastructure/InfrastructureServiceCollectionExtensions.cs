using FluentValidation;

using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Devices;
using Kalgee.Application.Users;
using Kalgee.Infrastructure.Email;
using Kalgee.Infrastructure.Idempotency;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;
using Kalgee.Infrastructure.Security;
using Kalgee.Infrastructure.Seed;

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
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.Configure<IdempotencyOptions>(configuration.GetSection(IdempotencyOptions.SectionName));
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddHostedService<IdempotencyCleanupService>();
        AddAuth(services, configuration);
        return services;
    }

    /// <summary>Authentication, sessions, password recovery and email (TS-002).</summary>
    private static void AddAuth(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .Validate(o => System.Text.Encoding.UTF8.GetByteCount(o.SigningKey) >= AuthOptions.MinSigningKeyBytes, "Auth:SigningKey must be at least 32 bytes (256 bits). Set it with user-secrets or the secret store.")
            .Validate(o => o.AdminBaseUrl is { IsAbsoluteUri: true }, "Auth:AdminBaseUrl must be the absolute URL of the admin app (used in reset and invite links).")
            .Validate(o => o.IdleTimeoutMinutes >= 1, "Auth:IdleTimeoutMinutes must be 1 or more.")
            .ValidateOnStart();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<SuperAdminSeedOptions>(configuration.GetSection(SuperAdminSeedOptions.SectionName));

        services.AddMemoryCache();
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IRefreshTokenService, RefreshTokenService>();
        services.AddSingleton<ILoginAttemptTracker, UnknownIdentifierLockout>();
        services.AddSingleton<ISessionCache, MemorySessionCache>();
        services.AddSingleton<ISecurityEventWriter, SecurityEventLogger>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<SmtpEmailSender>());
        services.AddHostedService(sp => sp.GetRequiredService<SmtpEmailSender>());

        services.AddScoped<SessionRevoker>();
        services.AddScoped<AuthService>();
        services.AddScoped<SessionService>();
        services.AddScoped<PasswordService>();
        services.AddScoped<DeviceService>();
        services.AddScoped<UserAccountService>();
        services.AddScoped<SuperAdminSeeder>();
        services.AddHostedService<SuperAdminSeedHostedService>();

        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();
        services.AddScoped<IValidator<RefreshRequest>, RefreshRequestValidator>();
        services.AddScoped<IValidator<ForgotPasswordRequest>, ForgotPasswordRequestValidator>();
        services.AddScoped<IValidator<ResetPasswordRequest>, ResetPasswordRequestValidator>();
        services.AddScoped<IValidator<ChangePasswordRequest>, ChangePasswordRequestValidator>();
        services.AddScoped<IValidator<PushTokenRequest>, PushTokenRequestValidator>();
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
