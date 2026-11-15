using FluentValidation;

using Kalgee.Application.Common.Errors;

namespace Kalgee.Api.Filters;

/// <summary>Runs the FluentValidation validator of the request DTO <typeparamref name="T"/>; failures become a 400 <c>validation-failed</c> with field errors (SEC-BE-007).</summary>
public sealed class ValidationFilter<T> : IEndpointFilter
    where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.Arguments.OfType<T>().FirstOrDefault()
            ?? throw new ValidationFailedException("body", "A request body is required.");
        var validator = context.HttpContext.RequestServices.GetRequiredService<IValidator<T>>();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        if (!result.IsValid)
        {
            var errors = result.Errors
                .GroupBy(f => ToCamelPath(f.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray());
            throw new ValidationFailedException(errors);
        }

        return await next(context);
    }

    private static string ToCamelPath(string path) =>
        string.Join('.', path.Split('.').Select(s => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..]));
}

public static class ValidationFilterExtensions
{
    /// <summary>Validates the bound request DTO before the idempotency filter and the endpoint run.</summary>
    public static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddEndpointFilter<RouteHandlerBuilder, ValidationFilter<TRequest>>();
    }
}
