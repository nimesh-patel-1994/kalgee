using FluentValidation;

using Kalgee.Api.Endpoints;
using Kalgee.Application.Common;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

    public string ConnectionString => _connectionString;

    /// <summary>Everything the API logged (Serilog picks up registered sinks), as rendered text plus exception text.</summary>
    public CollectingLogSink Logs { get; } = new();

    /// <summary>Creates the schema (including the test table) from the model. Call once after construction.</summary>
    public async Task CreateSchemaAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TestDbContext>().Database.EnsureCreatedAsync();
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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(_environment);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _connectionString }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<Serilog.Core.ILogEventSink>(Logs);
            if (!_withTestModel)
            {
                return;
            }

            services.AddDbContext<TestDbContext>(InfrastructureServiceCollectionExtensions.ConfigureDbContext);
            services.AddScoped<AppDbContext>(sp => sp.GetRequiredService<TestDbContext>());
            services.AddScoped<IValidator<CreateWidgetRequest>, CreateWidgetValidator>();
            services.AddSingleton<IEndpointMapper, TestEndpoints>();
            services.AddSingleton<IStartupFilter, TestAuthStartupFilter>();
        });
    }
}
