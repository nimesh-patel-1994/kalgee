using System.Collections.Concurrent;
using System.Security.Cryptography;

using FluentValidation;

using Kalgee.Api.Endpoints;
using Kalgee.Api.Startup;
using Kalgee.Application.Auth;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Imports;
using Kalgee.Infrastructure.Jobs;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;
using Kalgee.Infrastructure.Security;
using Kalgee.Migrations.Seed;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// The real API on a real PostgreSQL database with a fake clock, the test tenant table and the test endpoints.
/// <c>withTestModel: false</c> starts the plain production composition (contract test).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly string _environment;
    private readonly bool _withTestModel;

    public ApiFactory(string connectionString, string environment = "Development", bool withTestModel = true)
    {
        _connectionString = connectionString;
        _environment = environment;
        _withTestModel = withTestModel;
    }

    public FakeClock Clock { get; } = new();

    /// <summary>Uploaded files of this factory; removed with it.</summary>
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "kalgee-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Random per factory, so no key is written in the tests.</summary>
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public CapturingEmailSender Emails { get; } = new();

    public HookedPasswordHasher Hasher { get; } = new();

    /// <summary>Stands in for Razorpay: no test calls the network.</summary>
    public FakePaymentGateway Gateway { get; } = new();

    /// <summary>Users signed in through the test headers (see <see cref="StandInSessionCache"/>).</summary>
    public ConcurrentDictionary<Guid, bool> StandInSessions { get; } = new();

    /// <summary>
    /// The 15-minute job scheduler of the API; off, so a test runs the jobs itself with its fake clock. Set before the first
    /// client is created.
    /// </summary>
    public bool RunJobScheduler { get; set; }

    /// <summary>
    /// The TLS check of the database connection outside Development (SEC-002); off, because the test PostgreSQL has no TLS.
    /// Set before the first client is created.
    /// </summary>
    public bool KeepDatabaseSslGuard { get; set; }

    /// <summary>Extra configuration; set before the first client is created.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    /// <summary>Test doubles for the services of the application, applied after its own registrations.</summary>
    public List<Action<IServiceCollection>> ServiceOverrides { get; } = [];

    /// <summary>Holds back the processing of import jobs (see <see cref="InlineImportDispatcher"/>).</summary>
    public ImportSwitch Imports { get; } = new();

    public string ConnectionString => _connectionString;

    /// <summary>Everything the API logged (Serilog picks up registered sinks), as rendered text plus exception text.</summary>
    public CollectingLogSink Logs { get; } = new();

    /// <summary>
    /// Starts the host and creates the schema (including the test table) from the model, as the owner: the API's own role may not.
    /// Call once after construction.
    /// </summary>
    public async Task CreateSchemaAsync()
    {
        _ = Services;
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(PostgresFixture.AsOwner(_connectionString))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var owner = new TestDbContext(options, new RequestContext());
        await owner.Database.EnsureCreatedAsync();
        foreach (var sql in SchemaSql.Create.Append(SchemaSql.PlanNameIndex).Append(SchemaSql.LeastPrivilege).Append(SchemaSql.SubscriptionGrants).Append(SchemaSql.UsageCounterGrants)
            .Append(SchemaSql.NotificationGrants).Append(SchemaSql.BillingGrants).Append(SchemaSql.PaymentGrants)
            .Append(SchemaSql.OnlinePaymentGrants).Append(SchemaSql.GlobalCategoryNameIndex)
            .Append(SchemaSql.PlatformAdministrationGrants)
            .Append(SchemaSql.AuditPurgeDelete).Append(SchemaSql.OffboardingGrants)
            .Append(SchemaSql.UnitCodeIndex).Append(SchemaSql.CompanySetupGrants)
            .Append(SchemaSql.CompanySettingsDefaults).Append(SchemaSql.MasterConfigurationSchema)
            .Append(SchemaSql.CatalogueIndexes).Append(SchemaSql.CatalogueAndTaxGrants).Append(TaxSeed.Insert)
            .Append(SchemaSql.CategoryDepthTriggers).Append(SchemaSql.TaxRateChangeGrants)
            .Append(SchemaSql.ImportGrants)
            .Append(SchemaSql.ProductIndexes).Append(SchemaSql.ProductGrants).Append(SchemaSql.StockEngine)
            .Append(SchemaSql.StockMasters).Append(SchemaSql.PurchaseOrders).Append(SchemaSql.GoodsReceiptGrants)
            .Append(SchemaSql.PurchaseBills).Append(SchemaSql.PayablesAndReturns).Append(SchemaSql.Sales).Append(SchemaSql.InvoiceDocuments).Append(SchemaSql.Receivables).Append(SchemaSql.ReturnsAndChallans))
        {
            await owner.Database.ExecuteSqlRawAsync(sql);
        }
    }

    /// <summary>Set-up DDL of a test (for example a trigger that makes a write fail), run as the owner.</summary>
    public async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresFixture.AsOwner(_connectionString));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A context outside the HTTP pipeline for a given tenant and user, with the same interceptors as the API.</summary>
    public TestDbContext CreateDbContext(Guid? companyId, Guid? userId = null)
    {
        var context = new RequestContext { CompanyId = companyId, UserId = userId };
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(_connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new AuditColumnsInterceptor(Clock, context), new TenantGuardInterceptor(context))
            .Options;
        return new TestDbContext(options, context);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(_environment);
        builder.ConfigureAppConfiguration((_, config) => config
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _connectionString,
                ["ConnectionStrings:Purge"] = PostgresFixture.AsPurge(_connectionString),
                ["Auth:SigningKey"] = SigningKey,
                ["Auth:AdminBaseUrl"] = "http://admin.test",
                ["Share:PublicBaseUrl"] = "https://api.test",
                ["Email:Host"] = string.Empty,
                ["Seed:SuperAdmin:Email"] = string.Empty,
                ["Seed:SuperAdmin:Password"] = string.Empty,
                // Overrides a developer's user-secret; a test that needs the secret store sets its own key in Settings.
                ["Secrets:MasterKey"] = string.Empty,
                ["FileStorage:RootPath"] = StorageRoot,
            })
            .AddInMemoryCollection(Settings));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<IEmailSender>(Emails);
            services.AddSingleton<IPaymentGateway>(Gateway);
            services.AddSingleton<Serilog.Core.ILogEventSink>(Logs);
            foreach (var overrides in ServiceOverrides)
            {
                overrides(services);
            }

            if (!KeepDatabaseSslGuard && services.SingleOrDefault(d => d.ImplementationType == typeof(DatabaseSslGuard)) is { } sslGuard)
            {
                services.Remove(sslGuard);
            }

            if (!RunJobScheduler)
            {
                services.Remove(services.Single(d => d.ImplementationType == typeof(JobSchedulerService)));
            }

            if (!_withTestModel)
            {
                return;
            }

            services.AddSingleton<IPasswordHasher>(Hasher);
            services.AddSingleton(Imports);
            services.AddSingleton<IImportDispatcher, InlineImportDispatcher>();
            services.Remove(services.Single(d => d.ImplementationType == typeof(ImportWorker)));
            services.AddDbContext<TestDbContext>(InfrastructureServiceCollectionExtensions.ConfigureDbContext);
            services.AddScoped<AppDbContext>(sp => sp.GetRequiredService<TestDbContext>());
            services.AddScoped<IValidator<CreateWidgetRequest>, CreateWidgetValidator>();
            services.AddSingleton<IEndpointMapper, TestEndpoints>();
            services.AddSingleton<IStartupFilter, TestAuthStartupFilter>();
            services.AddSingleton<MemorySessionCache>();
            services.AddSingleton<ISessionCache>(sp => new StandInSessionCache(sp.GetRequiredService<MemorySessionCache>(), StandInSessions, Clock));
        });
    }
}
