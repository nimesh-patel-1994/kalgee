using System.Linq.Expressions;
using System.Security.Claims;

using FluentValidation;

using Kalgee.Api.Authorization;
using Kalgee.Api.Endpoints;
using Kalgee.Api.Filters;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Access;
using Kalgee.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.IntegrationTests.TestSupport;

public sealed record CreateWidgetRequest(string? Name);

public sealed record UpdateWidgetRequest(string Name, long Version);

public sealed record WidgetDto(Guid Id, string Name, long Version);

public sealed record WidgetRow(Guid Id, string Name, uint Version);

public sealed class CreateWidgetValidator : AbstractValidator<CreateWidgetRequest>
{
    public CreateWidgetValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(100);
    }
}

/// <summary>Test-only endpoints that exercise the API conventions of BE-004 and BE-005 end to end.</summary>
public sealed class TestEndpoints : IEndpointMapper
{
    public const string DelayHeader = "X-Test-Delay-Ms";

    private static readonly Dictionary<string, Expression<Func<Widget, object?>>> SortFields = new()
    {
        ["name"] = w => w.Name,
        ["createdAt"] = w => w.CreatedAt,
    };

    public void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // Anonymous, so the tests can also reach them without a user (fail-closed tenant checks).
        var widgets = app.MapV1().MapGroup("/test-widgets").AllowAnonymous();

        widgets.MapGet(string.Empty, async (TestDbContext db, int? page, int? pageSize, string? sort, CancellationToken ct) =>
        {
            var request = PageRequest.Create(page, pageSize);
            var spec = SortSpec<Widget>.Parse(sort, SortFields, "name");
            // xmin (xid) cannot be cast to bigint in SQL, so the version is projected as uint and widened in memory.
            var result = await db.Widgets.ToPageResultAsync(request, spec, w => new WidgetRow(w.Id, w.Name, w.Version), ct);
            return Results.Ok(new PageResult<WidgetDto>(result.Items.Select(r => new WidgetDto(r.Id, r.Name, r.Version)).ToList(), result.Page, result.PageSize, result.TotalCount, result.HasNextPage));
        });

        widgets.MapPost(string.Empty, async (CreateWidgetRequest body, TestDbContext db, HttpRequest http, CancellationToken ct) =>
            {
                if (http.Headers.TryGetValue(DelayHeader, out var delay))
                {
                    await Task.Delay(int.Parse(delay.ToString(), System.Globalization.CultureInfo.InvariantCulture), ct);
                }

                var widget = new Widget(body.Name!);
                db.Widgets.Add(widget);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/v1/test-widgets/{widget.Id}", new WidgetDto(widget.Id, widget.Name, widget.Version));
            })
            .WithValidation<CreateWidgetRequest>()
            .WithIdempotency();

        // A handler that returns a plain object (no IResult) and one that returns an IResult without a status code.
        widgets.MapPost("plain", async (CreateWidgetRequest body, TestDbContext db, CancellationToken ct) =>
            {
                var widget = new Widget(body.Name!);
                db.Widgets.Add(widget);
                await db.SaveChangesAsync(ct);
                return new WidgetDto(widget.Id, widget.Name, widget.Version);
            })
            .WithIdempotency();
        widgets.MapPost("no-status", () => new NoStatusResult()).WithIdempotency();

        widgets.MapPatch("{widgetId:guid}", async (Guid widgetId, UpdateWidgetRequest body, TestDbContext db, CancellationToken ct) =>
        {
            var widget = await db.Widgets.FirstOrDefaultAsync(w => w.Id == widgetId, ct)
                ?? throw new Kalgee.Application.Common.Errors.NotFoundException();
            widget.Name = body.Name;
            db.Entry(widget).Property(w => w.Version).OriginalValue = checked((uint)body.Version);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new WidgetDto(widget.Id, widget.Name, widget.Version));
        });

        // A module only some plans enable; no real endpoint of such a module exists yet.
        app.MapGet("/v1/test-modules/products", () => Results.NoContent()).RequirePermission("products", PermissionAction.View);

        app.MapGet("/v1/test-errors/boom", () =>
        {
            throw new InvalidOperationException("secret-internal-detail postgres password=hunter2"); // secret-scan:ignore (fake value: the test proves it never reaches the response)
        }).AllowAnonymous();

        app.MapGet("/v1/test-errors/database", () =>
        {
            throw new DbUpdateException("save failed", new Npgsql.PostgresException(
                "violates foreign key constraint", "ERROR", "ERROR", Npgsql.PostgresErrorCodes.ForeignKeyViolation, constraintName: "fk_test_untranslated"));
        }).AllowAnonymous();
    }
}

internal sealed class NoStatusResult : IResult
{
    public Task ExecuteAsync(HttpContext httpContext) => Task.CompletedTask;
}

/// <summary>Stand-in for signing in, for the convention tests: reads the user and company from test headers. The authentication tests use real tokens.</summary>
public sealed class TestAuthStartupFilter : IStartupFilter
{
    public const string UserHeader = "X-Test-User";
    public const string CompanyHeader = "X-Test-Company";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                var claims = new List<Claim>();
                if (context.Request.Headers.TryGetValue(UserHeader, out var user))
                {
                    claims.Add(new Claim("sub", user.ToString()));
                    claims.Add(new Claim("sid", user.ToString()));
                }

                if (context.Request.Headers.TryGetValue(CompanyHeader, out var company))
                {
                    claims.Add(new Claim("cid", company.ToString()));
                }

                if (claims.Count > 0)
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
                }

                await nextMiddleware(context);
            });
            next(app);
        };
    }
}
