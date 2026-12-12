using Kalgee.Api.RateLimiting;
using Kalgee.Application.Common;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Kalgee.Api.Health;

/// <summary>Contract schema <c>Health</c> (DTO suffix is trimmed in the OpenAPI schema id).</summary>
public sealed record HealthDto(ServiceState Status, IReadOnlyDictionary<string, string> Checks, DateTimeOffset ServerTime);

/// <summary>Written as <c>healthy</c> or <c>unhealthy</c>.</summary>
public enum ServiceState
{
    Healthy,
    Unhealthy,
}

public static class HealthEndpoints
{
    /// <summary><c>GET /health</c>: unversioned, anonymous, 200 healthy or 503 when the database is unreachable.</summary>
    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet("/health", async (HealthCheckService health, IClock clock, CancellationToken cancellationToken) =>
            {
                var report = await health.CheckHealthAsync(cancellationToken);
                var healthy = report.Status == HealthStatus.Healthy;
                var dto = new HealthDto(
                    healthy ? ServiceState.Healthy : ServiceState.Unhealthy,
                    report.Entries.ToDictionary(e => e.Key, e => e.Value.Status == HealthStatus.Healthy ? "healthy" : "unhealthy"),
                    clock.UtcNow);
                return Results.Json(dto, statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
            })
            .WithName("getHealth")
            .WithTags("Health")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.Health)
            .Produces<HealthDto>(StatusCodes.Status200OK)
            .Produces<HealthDto>(StatusCodes.Status503ServiceUnavailable);
        return app;
    }
}
