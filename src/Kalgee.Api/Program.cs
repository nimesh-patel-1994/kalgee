using Kalgee.Api.Endpoints;
using Kalgee.Api.Errors;
using Kalgee.Api.Health;
using Kalgee.Api.Middleware;
using Kalgee.Application.Common;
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
    .Destructure.With<RedactionPolicy>()
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsExceptionHandler.Customize);
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

// The contract (docs/api-contract.yaml) is OpenAPI 3.0.3, so the generated document is emitted as 3.0 too (BE-004).
// Contract schema names have no "Dto" suffix (HealthDto -> Health).
builder.Services.AddOpenApi(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
    options.CreateSchemaReferenceId = type =>
    {
        var name = OpenApiOptions.CreateDefaultSchemaReferenceId(type);
        return name is not null && name.EndsWith("Dto", StringComparison.Ordinal) ? name[..^3] : name;
    };
});

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(corsOrigins)
    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
    .WithHeaders("Authorization", "Content-Type", "Idempotency-Key", "X-Requested-With")));

var app = builder.Build();

// Pipeline order (TS-001 step 2). Rate limiter, authentication, session check and authorization join in WB-1.1.2/1.1.3.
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

app.UseMiddleware<RequestBufferingMiddleware>();
app.UseMiddleware<TenantResolutionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealth();
foreach (var mapper in app.Services.GetServices<IEndpointMapper>())
{
    mapper.Map(app);
}

app.Run();

/// <summary>Entry point type, public so integration tests can start the API with WebApplicationFactory.</summary>
public partial class Program;
