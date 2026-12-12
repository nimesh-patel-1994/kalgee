using System.Threading.RateLimiting;

using Kalgee.Api.Errors;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;

namespace Kalgee.Api.RateLimiting;

/// <summary>
/// The <c>uploads</c> limit: 30 uploads a minute per signed-in user (REQ-126, SEC-BE-013), 429 with <c>Retry-After</c>. An
/// endpoint filter, not a policy of the rate limiter middleware, which runs before the user is known.
/// shortcut(BE-070): the counters are in the memory of this instance; move to a shared store when the API runs on more than one
/// instance (SD-010).
/// </summary>
public sealed class UploadRateLimiter : IEndpointFilter, IDisposable
{
    public const int PerMinute = 30;

    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(
        userId => RateLimitPartition.GetFixedWindowLimiter(
            userId,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var userId = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().UserId ?? throw new ForbiddenException();
        using var lease = _limiter.AttemptAcquire(userId);
        return lease.IsAcquired
            ? await next(context)
            : throw new TooManyRequestsException(ProblemCodes.RateLimited, "Too many uploads. Try again shortly.", AuthRateLimits.RetryAfterSeconds(lease));
    }

    public void Dispose() => _limiter.Dispose();
}
