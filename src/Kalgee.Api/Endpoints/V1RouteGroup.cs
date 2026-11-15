namespace Kalgee.Api.Endpoints;

/// <summary>Every business route lives under <c>/v1</c>; the contract allows no breaking change inside v1 (SD-107).</summary>
public static class V1RouteGroup
{
    public const string Prefix = "/v1";

    public static RouteGroupBuilder MapV1(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapGroup(Prefix);
    }
}

/// <summary>
/// Extension seam: each <c>XxxEndpoints</c> feature class maps its routes through this. The test host adds mappers
/// for test-only endpoints (paging, idempotency, errors) that exercise the conventions before real create/list
/// endpoints exist (they arrive from WB-1.1.3).
/// </summary>
public interface IEndpointMapper
{
    void Map(IEndpointRouteBuilder app);
}
