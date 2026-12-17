using System.Globalization;
using System.Threading.RateLimiting;

using Kalgee.Api.Errors;
using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common.Errors;

using Microsoft.AspNetCore.RateLimiting;

namespace Kalgee.Api.RateLimiting;

/// <summary>
/// The per-IP limits of the anonymous endpoints, authentication and the payment webhook (SEC-BE-002, SEC-BE-011, SEC-013): 429
/// with <c>Retry-After</c>.
/// shortcut(BE-008): the counters are in the memory of this instance; move to a shared store when the API runs on more than one
/// instance (SD-010).
/// </summary>
public static class AuthRateLimits
{
    public const string Login = "login";
    public const string Refresh = "refresh";
    public const string Forgot = "forgot";
    public const string Reset = "reset";
    public const string RazorpayWebhook = "razorpay-webhook";
    public const string Health = "health";
    public const string SharedDocument = "shared-document";
    public const int SharedDocumentPerMinute = 30;
    public const int HealthPerMinute = 300;

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ForgotIdentifierLimiter>();
        services.AddSingleton<UploadRateLimiter>();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // The body (code rate-limited) is written by the status code pages.
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = RetryAfterSeconds(context.Lease).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            AddPerIp(options, Login, 10, TimeSpan.FromMinutes(1));
            AddPerIp(options, Refresh, 30, TimeSpan.FromMinutes(1));
            AddPerIp(options, Forgot, 10, TimeSpan.FromHours(1));
            AddPerIp(options, Reset, 10, TimeSpan.FromHours(1));
            // Generous: the gateway sends from few addresses and repeats what was refused.
            AddPerIp(options, RazorpayWebhook, 120, TimeSpan.FromMinutes(1));
            // Start and smoke scripts poll about once a second, container probes every few seconds (SEC-013).
            AddPerIp(options, Health, HealthPerMinute, TimeSpan.FromMinutes(1));
            // Anonymous and renders a PDF (SEC-BE-028).
            AddPerIp(options, SharedDocument, SharedDocumentPerMinute, TimeSpan.FromMinutes(1));
        });
    }

    internal static int RetryAfterSeconds(RateLimitLease lease) =>
        lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) : 60;

    private static void AddPerIp(RateLimiterOptions options, string policy, int permits, TimeSpan window) =>
        options.AddPolicy(policy, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 }));
}

/// <summary>At most 3 reset requests per hour for one identifier, whether or not an account exists (SEC-BE-002).</summary>
public sealed class ForgotIdentifierLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        identifier => RateLimitPartition.GetFixedWindowLimiter(
            identifier,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));

    /// <summary>Counts one request for the identifier; throws 429 when its hourly allowance is used up.</summary>
    public void Take(ForgotPasswordRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var lease = _limiter.AttemptAcquire(LoginIdentifier.Parse(request.Identifier).Key);
        if (!lease.IsAcquired)
        {
            throw new TooManyRequestsException(ProblemCodes.RateLimited, "Too many requests. Try again later.", AuthRateLimits.RetryAfterSeconds(lease));
        }
    }

    public void Dispose() => _limiter.Dispose();
}
