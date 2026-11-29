using System.Threading.RateLimiting;

using Kalgee.Api.Errors;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Limits;
using Kalgee.Infrastructure.Usage;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Kalgee.Api.RateLimiting;

/// <summary>Configuration section <c>CompanyRateLimit</c>: fair use of one company (TS-009 step 3).</summary>
public sealed class CompanyRateLimitOptions
{
    public const string SectionName = "CompanyRateLimit";

    /// <summary>The refill rate when the plan cycle sets none.</summary>
    public int RequestsPerMinute { get; set; } = 600;

    /// <summary>The size of the bucket: how many requests may arrive at once.</summary>
    public int Burst { get; set; } = 100;
}

/// <summary>
/// A token bucket per company (SEC-013).
/// shortcut(BE-025): the buckets are in the memory of this instance; move to a shared store when the API runs on more than one
/// instance (SD-010).
/// </summary>
public sealed class CompanyRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<(Guid CompanyId, int PerMinute)> _limiter;

    public CompanyRateLimiter(IOptions<CompanyRateLimitOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DefaultPerMinute = options.Value.RequestsPerMinute;
        var burst = options.Value.Burst;
        // The rate is part of the key, so a changed plan gets a new bucket.
        _limiter = PartitionedRateLimiter.Create<(Guid CompanyId, int PerMinute), (Guid CompanyId, int PerMinute)>(
            company => RateLimitPartition.GetTokenBucketLimiter(
                company,
                key => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = burst,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1) / key.PerMinute,
                    QueueLimit = 0,
                }));
    }

    public int DefaultPerMinute { get; }

    public RateLimitLease Take(Guid companyId, int perMinute) => _limiter.AttemptAcquire((companyId, perMinute));

    public void Dispose() => _limiter.Dispose();
}

/// <summary>
/// Limits and meters every authenticated request made for a company, 'login as' included. The Super Admin, anonymous routes and
/// health keep their own limits. Runs after the tenant is resolved; only admitted requests are metered.
/// </summary>
public sealed class CompanyRateLimitMiddleware
{
    /// <summary>How long the rate of a plan is remembered, so a plan change applies within this time.</summary>
    private static readonly TimeSpan RateCacheTime = TimeSpan.FromMinutes(1);

    private readonly RequestDelegate _next;
    private readonly CompanyRateLimiter _limiter;
    private readonly UsageMeter _meter;
    private readonly IMemoryCache _rates;

    public CompanyRateLimitMiddleware(RequestDelegate next, CompanyRateLimiter limiter, UsageMeter meter, IMemoryCache rates)
    {
        _next = next;
        _limiter = limiter;
        _meter = meter;
        _rates = rates;
    }

    public async Task InvokeAsync(HttpContext context, RequestContext request)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(request);
        if (request.CompanyId is { } companyId && context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is null)
        {
            var key = (typeof(CompanyRateLimitMiddleware), companyId);
            if (!_rates.TryGetValue(key, out int perMinute))
            {
                var limits = context.RequestServices.GetRequiredService<ILimitService>();
                perMinute = await limits.GetApiRequestsPerMinuteAsync(context.RequestAborted) ?? _limiter.DefaultPerMinute;
                _rates.Set(key, perMinute, RateCacheTime);
            }

            using var lease = _limiter.Take(companyId, perMinute);
            if (!lease.IsAcquired)
            {
                throw new TooManyRequestsException(
                    ProblemCodes.RateLimited, "Your company sends too many requests. Try again shortly.", AuthRateLimits.RetryAfterSeconds(lease));
            }

            _meter.CountRequest(companyId);
        }

        await _next(context);
    }
}

public static class CompanyRateLimitSetup
{
    public static IServiceCollection AddCompanyRateLimit(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<CompanyRateLimitOptions>()
            .BindConfiguration(CompanyRateLimitOptions.SectionName)
            .Validate(o => o.RequestsPerMinute >= 1 && o.Burst >= 1, "CompanyRateLimit:RequestsPerMinute and CompanyRateLimit:Burst must be 1 or more.")
            .ValidateOnStart();
        return services.AddSingleton<CompanyRateLimiter>();
    }
}
