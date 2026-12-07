using System.Data.Common;
using System.Diagnostics;
using System.Globalization;

using Kalgee.Api.Middleware;
using Kalgee.Application.Common.Errors;

using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace Kalgee.Api.Errors;

/// <summary>
/// The one place where exceptions become problem+json (SD-107, SEC-BE-008): <c>type</c>, <c>title</c>, <c>status</c>,
/// <c>code</c>, <c>traceId</c> and field <c>errors</c> only. Unexpected exceptions return a generic 500 with no internals.
/// </summary>
public sealed partial class ProblemDetailsExceptionHandler : IExceptionHandler
{
    private readonly IHostEnvironment _environment;
    private readonly ICorsService _cors;
    private readonly ICorsPolicyProvider _corsPolicies;
    private readonly IProblemDetailsService _problems;
    private readonly ILogger<ProblemDetailsExceptionHandler> _logger;

    public ProblemDetailsExceptionHandler(IProblemDetailsService problems, ILogger<ProblemDetailsExceptionHandler> logger, IHostEnvironment environment, ICorsService cors, ICorsPolicyProvider corsPolicies)
    {
        _environment = environment;
        _cors = cors;
        _corsPolicies = corsPolicies;
        _problems = problems;
        _logger = logger;
    }

    /// <summary>Adds <c>code</c>, <c>type</c> and <c>traceId</c> to every problem response, also those written by status-code pages.</summary>
    public static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var problem = context.ProblemDetails;
        if (!problem.Extensions.TryGetValue("code", out var code) || code is not string)
        {
            code = ProblemCodes.FromStatus(problem.Status ?? 500);
            problem.Extensions["code"] = code;
        }

        problem.Type = ProblemCodes.TypePrefix + code;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            return await WriteAsync(httpContext, exception);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Without this, a failure while writing the problem would leave the original error unlogged.
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
            LogHandlerFailed(failure.GetType().FullName ?? "Exception", exception.GetType().FullName ?? "Exception", traceId);
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            }

            return true;
        }
    }

    private async ValueTask<bool> WriteAsync(HttpContext httpContext, Exception exception)
    {
        var problem = Map(exception);
        // A gateway failure is expected and logged by the gateway client.
        if (problem.Status >= 500 && exception is not PaymentGatewayException)
        {
            // Exception messages can hold secrets (connection strings, values): outside Development only type and traceId are logged.
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
            if (_environment.IsDevelopment())
            {
                LogUnhandledDetailed(exception, traceId);
            }
            else
            {
                LogUnhandled(exception.GetType().FullName ?? "Exception", traceId);
            }

            // EF's own error events are quiet for unique and foreign-key violations, so an untranslated one is named here.
            // State and constraint are schema names; the message and detail can hold values and are left out.
            if ((exception as DbException ?? exception.InnerException as DbException) is { SqlState: { } sqlState } database)
            {
                LogDatabaseFailure(sqlState, (database as PostgresException)?.ConstraintName ?? "none", traceId);
            }
        }

        // The exception middleware clears the response headers; put back the ones the earlier middleware set.
        SecurityHeadersMiddleware.Apply(httpContext.Response);
        var corsPolicy = await _corsPolicies.GetPolicyAsync(httpContext, null);
        if (corsPolicy is not null)
        {
            _cors.ApplyResult(_cors.EvaluatePolicy(httpContext, corsPolicy), httpContext.Response);
        }

        if (exception is TooManyRequestsException throttled)
        {
            httpContext.Response.Headers.RetryAfter = throttled.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        }
        else if (exception is ConflictException { RetryAfterSeconds: { } retryAfter })
        {
            httpContext.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
        }

        httpContext.Response.StatusCode = problem.Status ?? 500;
        return await _problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    /// <summary>The problem body the handler writes for <paramref name="exception"/>, for a response stored with an Idempotency-Key.</summary>
    internal static ProblemDetails ToProblem(Exception exception, string traceId)
    {
        var problem = Map(exception);
        problem.Type = ProblemCodes.TypePrefix + problem.Extensions["code"];
        problem.Extensions["traceId"] = traceId;
        return problem;
    }

    private static ProblemDetails Map(Exception exception) => exception switch
    {
        ValidationFailedException v => Build(400, v.Code, "Validation failed", v.Message, v.Errors),
        NotFoundException e => Build(404, e.Code, "Not found", e.Message),
        ForbiddenException e => Build(403, e.Code, "Forbidden", e.Message),
        AccessRefusedException e => Build(403, e.Code, "Forbidden", e.Message),
        UnauthenticatedException e => Build(401, e.Code, "Not signed in", e.Message),
        InvalidRequestException e => Build(400, e.Code, "Bad request", e.Message),
        TooManyRequestsException e => Build(429, e.Code, "Too many requests", e.Message),
        ConflictException e => Build(409, e.Code, "Conflict", e.Message),
        BusinessRuleException e => (e.Extensions ?? new Dictionary<string, object>()).Aggregate(
            Build(422, e.Code, "Business rule refused", e.Message, e.Errors),
            (problem, extension) => With(problem, extension.Key, extension.Value)),
        PaymentGatewayException e => Build(502, e.Code, "Payment gateway error", e.Message),
        PayloadTooLargeException e => With(Build(413, e.Code, "Payload too large", e.Message), "maxBytes", e.MaxBytes),
        UnsupportedFileTypeException e => Build(415, e.Code, "Unsupported media type", e.Message),
        DbUpdateConcurrencyException => Build(409, ProblemCodes.ConflictVersion, "Conflict", "The record was changed by someone else. Reload and try again."),
        BadHttpRequestException e => Build(e.StatusCode, ProblemCodes.FromStatus(e.StatusCode), "Bad request", "The request could not be read."),
        _ => Build(500, ProblemCodes.InternalError, "Internal error", null),
    };

    private static ProblemDetails With(ProblemDetails problem, string name, object value)
    {
        problem.Extensions[name] = value;
        return problem;
    }

    private static ProblemDetails Build(int status, string code, string title, string? detail, IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        if (errors is not null)
        {
            problem.Extensions["errors"] = errors;
        }

        return problem;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception {ExceptionType} (traceId {TraceId})")]
    private partial void LogUnhandled(string exceptionType, string traceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception (traceId {TraceId})")]
    private partial void LogUnhandledDetailed(Exception exception, string traceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled database failure: state {SqlState}, constraint {Constraint} (traceId {TraceId})")]
    private partial void LogDatabaseFailure(string sqlState, string constraint, string traceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The exception handler failed with {HandlerExceptionType} while handling {ExceptionType} (traceId {TraceId})")]
    private partial void LogHandlerFailed(string handlerExceptionType, string exceptionType, string traceId);
}
