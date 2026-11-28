using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Users;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kalgee.Infrastructure.Seed;

/// <summary>Configuration section <c>Seed:SuperAdmin</c>; the password comes from user-secrets or the secret store (SEC-001).</summary>
public sealed class SuperAdminSeedOptions
{
    public const string SectionName = "Seed:SuperAdmin";

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FullName { get; set; } = "Super Admin";
}

public enum SeedOutcome
{
    NotConfigured,
    AlreadyPresent,
    Created,
    Refused,
}

/// <summary>
/// Creates the Super Admin once from configuration (TS-002 data model): nothing happens without both email and password,
/// and an existing user with that email is left untouched. Credentials are never in code or migrations.
/// </summary>
[AllowCrossTenantQuery("The Super Admin row has no company, so the seeder reads users without the tenant filter.")]
public sealed partial class SuperAdminSeeder
{
    private readonly IAppDbContext _db;
    private readonly UserAccountService _accounts;
    private readonly SuperAdminSeedOptions _options;
    private readonly ILogger<SuperAdminSeeder> _logger;

    public SuperAdminSeeder(IAppDbContext db, UserAccountService accounts, IOptions<SuperAdminSeedOptions> options, ILogger<SuperAdminSeeder> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _accounts = accounts;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SeedOutcome> SeedAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Email) || string.IsNullOrEmpty(_options.Password))
        {
            LogNotConfigured();
            return SeedOutcome.NotConfigured;
        }

        var email = EmailAddress.Normalize(_options.Email);
        if (email is null)
        {
            LogRefused("Seed:SuperAdmin:Email is not a valid email address");
            return SeedOutcome.Refused;
        }

        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, cancellationToken))
        {
            return SeedOutcome.AlreadyPresent;
        }

        try
        {
            await _accounts.CreateSuperAdminAsync(_options.FullName, email, _options.Password, cancellationToken);
        }
        catch (ConflictException)
        {
            return SeedOutcome.AlreadyPresent;
        }
        catch (ValidationFailedException ex)
        {
            LogRefused(string.Join("; ", ex.Errors.SelectMany(e => e.Value)));
            return SeedOutcome.Refused;
        }

        var masked = IdentifierMasker.Mask(email);
        LogCreated(masked);
        return SeedOutcome.Created;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Super Admin not seeded: set Seed:SuperAdmin:Email and Seed:SuperAdmin:Password (user-secrets) to create it")]
    private partial void LogNotConfigured();

    [LoggerMessage(Level = LogLevel.Error, Message = "Super Admin not seeded: {Reason}")]
    private partial void LogRefused(string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Super Admin {Email} created")]
    private partial void LogCreated(string email);
}

/// <summary>Runs the seeder once when the API starts; a database that is not reachable or not migrated yet is logged, not fatal.</summary>
public sealed partial class SuperAdminSeedHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SuperAdminSeedHostedService> _logger;

    public SuperAdminSeedHostedService(IServiceScopeFactory scopes, ILogger<SuperAdminSeedHostedService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<SuperAdminSeeder>().SeedAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The message can hold connection details, so only the type is logged (SEC-006).
            LogFailed(ex.GetType().FullName ?? "Exception");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Error, Message = "Super Admin seeding failed with {ExceptionType}; the API continues without it")]
    private partial void LogFailed(string exceptionType);
}
