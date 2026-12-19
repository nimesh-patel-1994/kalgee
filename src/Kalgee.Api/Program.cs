using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using Kalgee.Api.Authentication;
using Kalgee.Api.Authorization;
using Kalgee.Api.Endpoints;
using Kalgee.Api.Endpoints.Platform;
using Kalgee.Api.Errors;
using Kalgee.Api.Health;
using Kalgee.Api.Middleware;
using Kalgee.Api.RateLimiting;
using Kalgee.Api.Startup;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.CompanySetup;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.CompanySetup;
using Kalgee.Infrastructure;
using Kalgee.Infrastructure.Logging;

using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

// Logging (SD-110, SEC-006): structured JSON to the console, sensitive properties masked.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    // The framework's exception-handler log carries the exception message (may hold secrets); ProblemDetailsExceptionHandler logs instead.
    .MinimumLevel.Override("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", Serilog.Events.LogEventLevel.Fatal)
    .Enrich.FromLogContext()
    // After the log context, which brings the request path into every event.
    .Enrich.With<ShareTokenRedaction>()
    .Destructure.With<RedactionPolicy>()
    .Filter.ByExcluding(ExpectedRefusalLogFilter.IsExpectedRefusal)
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

// Request size (SEC-014): 1 MB unless the endpoint raises it (uploads, imports).
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = RequestBufferingMiddleware.MaxBodyBytes);
builder.Services.AddKalgeeRequestTimeouts();
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

builder.Services.AddInfrastructure(builder.Configuration);
// Before the role guard: a connection string without TLS is refused before anything connects (SEC-002).
if (!builder.Environment.IsDevelopment())
{
    builder.Services.AddHostedService<DatabaseSslGuard>();
}

builder.Services.AddDatabaseRoleGuard();
builder.Services.AddKalgeeAuthentication();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDevelopmentSigningKey();
}

builder.Services.AddKalgeeAuthorization();
builder.Services.AddAuthRateLimits();
builder.Services.AddCompanyRateLimit();
builder.Services.AddScoped<Kalgee.Api.Filters.IdempotencyContext>();
builder.Services.AddScoped<Kalgee.Application.Common.Idempotency.IIdempotencyContext>(sp => sp.GetRequiredService<Kalgee.Api.Filters.IdempotencyContext>());

// Contract enums are snake_case text (role_kind "super_admin"); enum numbers and quoted numbers are refused.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.MaxDepth = 32;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
});

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsExceptionHandler.Customize);
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

// The contract (docs/api-contract.yaml) is OpenAPI 3.0.3, so the generated document is emitted as 3.0 too (BE-004).
// Contract schema names have no "Dto" suffix (HealthDto -> Health).
builder.Services.AddOpenApi(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
    options.AddSchemaTransformer((schema, context, _) =>
    {
        if ((Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type).IsEnum)
        {
            schema.Type = JsonSchemaType.String;
        }

        return Task.CompletedTask;
    });
    // The stock rules are fixed: the contract gives each flag the one value it can have.
    options.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonTypeInfo.Type == typeof(StockRulesDto))
        {
            ((OpenApiSchema)schema.Properties!["fefo"]).Enum = [JsonValue.Create(StockRules.Fefo)];
            ((OpenApiSchema)schema.Properties!["negativeStockAllowed"]).Enum = [JsonValue.Create(StockRules.NegativeStockAllowed)];
        }

        return Task.CompletedTask;
    });
    // The inbox lists stock requests only; purchase order approvals have their own operations (OQ-58).
    options.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonTypeInfo.Type == typeof(ApprovalRequestType))
        {
            schema.Enum = [JsonValue.Create("stock-adjustment"), JsonValue.Create("stock-wastage")];
        }

        return Task.CompletedTask;
    });
    options.CreateSchemaReferenceId = type =>
    {
        var name = OpenApiOptions.CreateDefaultSchemaReferenceId(type);
        // A page of rows is "Page<Row>" in the contract (PageResult<SessionDto> is PageSession).
        if (name is not null && type.Type.IsGenericType && type.Type.GetGenericTypeDefinition() == typeof(PageResult<>))
        {
            name = "Page" + type.Type.GetGenericArguments()[0].Name;
        }

        return name is not null && name.EndsWith("Dto", StringComparison.Ordinal) ? name[..^3] : name;
    };
});

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(corsOrigins)
    .AllowCredentials()
    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
    .WithHeaders("Authorization", "Content-Type", "Idempotency-Key", "X-Requested-With")
    .WithExposedHeaders("Retry-After", "Content-Disposition")));

var app = builder.Build();

// Pipeline order (TS-001 step 2).
// shortcut(BE-005): only loopback proxies are trusted for X-Forwarded-*, so behind another proxy the per-IP limits see the
// proxy's address; upgrade by configuring the known proxies when hosting is decided (SD-010).
app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });
app.UseSerilogRequestLogging(options => options.EnrichDiagnosticContext = (diagnostics, http) =>
{
    var context = http.RequestServices.GetRequiredService<RequestContext>();
    diagnostics.Set("TraceId", http.TraceIdentifier);
    diagnostics.Set("UserId", context.UserId);
    diagnostics.Set("CompanyId", context.CompanyId);
});
// Security headers and CORS come first so that problem responses written by the exception handler carry them too.
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.UseRequestTimeouts();
app.UseMiddleware<RequestBufferingMiddleware>();
app.UseMiddleware<EndedSessionCookieMiddleware>();
app.UseAuthentication();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseMiddleware<CompanyRateLimitMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous()
        .WithMetadata(new CrossTenantExemptAttribute("The OpenAPI document of the Development host: the parameter names a document, there is no tenant data."));
}

app.MapHealth();
app.MapAuth();
app.MapSessions();
app.MapDevices();
app.MapMe();
app.MapRoles();
app.MapMasters();
app.MapTax();
app.MapImportExport();
app.MapProducts();
app.MapStock();
app.MapStockMasters();
app.MapPurchaseOrders();
app.MapGoodsReceipts();
app.MapPurchaseBills();
app.MapPayables();
app.MapCustomers();
app.MapSales();
app.MapSalesDocuments();
app.MapReceivables();
app.MapSalesReturns();
app.MapSharedDocuments();
app.MapBarcodes();
app.MapCompanySetup();
app.MapStaff();
app.MapAudit();
app.MapFiles();
app.MapAdminRoles();
app.MapCompanies();
app.MapPlans();
app.MapSubscriptions();
app.MapPlatformBilling();
app.MapPlatformAdministration();
app.MapAnnouncements();
app.MapCompanyBilling();
app.MapWebhooks();
app.MapReference();
app.MapNotifications();
foreach (var mapper in app.Services.GetServices<IEndpointMapper>())
{
    mapper.Map(app);
}

app.Run();

/// <summary>Entry point type, public so integration tests can start the API with WebApplicationFactory.</summary>
public partial class Program;
