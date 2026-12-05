using Kalgee.Api.RateLimiting;
using Kalgee.Application.Billing;

namespace Kalgee.Api.Endpoints;

/// <summary>The contract's webhook body; the endpoint reads the raw bytes, which the signature covers.</summary>
public sealed record RazorpayEventDto;

/// <summary>Calls from outside, anonymous and verified by signature (TS-022 step 4).</summary>
public static class WebhookEndpoints
{
    public static IEndpointRouteBuilder MapWebhooks(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapV1().MapGroup("/webhooks").WithTags("Subscription billing")
            .MapPost("razorpay", async (HttpRequest request, RazorpayWebhookService service, CancellationToken cancellationToken) =>
            {
                var body = await ReadAsync(request, cancellationToken);
                await service.ProcessAsync(
                    body,
                    request.Headers["X-Razorpay-Signature"].ToString(),
                    request.Headers["X-Razorpay-Event-Id"].ToString(),
                    cancellationToken);
                return Results.Ok();
            })
            .WithName("razorpayWebhook")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimits.RazorpayWebhook)
            .Accepts<RazorpayEventDto>("application/json")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status413PayloadTooLarge)
            .Produces(StatusCodes.Status429TooManyRequests);
        return app;
    }

    /// <summary>The raw body, read no further than one byte past the limit; longer is 413.</summary>
    private static async Task<ReadOnlyMemory<byte>> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength is null or <= RazorpayWebhookService.MaxBodyBytes)
        {
            var buffer = new byte[RazorpayWebhookService.MaxBodyBytes + 1];
            var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
            if (length <= RazorpayWebhookService.MaxBodyBytes)
            {
                return buffer.AsMemory(0, length);
            }
        }

        throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
    }
}
