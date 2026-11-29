using Kalgee.Api.Authorization;
using Kalgee.Application.Audit;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;

namespace Kalgee.Api.Endpoints;

/// <summary>The company's audit trail; read-only (TS-004 step 5).</summary>
public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAudit(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapV1().WithTags("Audit")
            .MapGet("audit-log", async (int? page, int? pageSize, DateTimeOffset? from, DateTimeOffset? to, string? entityType, Guid? entityId, Guid? actorUserId, AuditQueryService service, CancellationToken cancellationToken) =>
                Results.Ok(await service.ListAsync(new AuditQuery(page, pageSize, from, to, entityType, entityId, actorUserId), cancellationToken)))
            .WithName("listAuditLog")
            .RequirePermission(ModuleCatalogue.Audit, PermissionAction.View)
            .Produces<PageResult<AuditEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
        return app;
    }
}
