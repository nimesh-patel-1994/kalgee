using Microsoft.AspNetCore.Http.Timeouts;

namespace Kalgee.Api.Startup;

/// <summary>Request timeouts (SEC-014): 30 s; files, imports, exports, reports and PDFs get <see cref="LongRunning"/>.</summary>
public static class RequestTimeouts
{
    private const string LongRunning = "long-running";

    public static readonly TimeSpan Default = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongRunningLimit = TimeSpan.FromMinutes(2);

    /// <summary>Endpoint metadata for the longer limit.</summary>
    public static readonly RequestTimeoutAttribute LongRunningEndpoint = new(LongRunning);

    public static IServiceCollection AddKalgeeRequestTimeouts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddRequestTimeouts(options =>
        {
            options.DefaultPolicy = new RequestTimeoutPolicy { Timeout = Default };
            options.AddPolicy(LongRunning, LongRunningLimit);
        });
    }
}
