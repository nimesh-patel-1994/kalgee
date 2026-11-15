namespace Kalgee.Api.Errors;

/// <summary>
/// Machine codes of problem details (<c>urn:kalgee:problem:&lt;code&gt;</c>), defined in one place (SD-107, BE-REV-003).
/// Typed application exceptions carry their own code; these are the codes the handler itself assigns.
/// </summary>
public static class ProblemCodes
{
    public const string TypePrefix = "urn:kalgee:problem:";

    public const string ValidationFailed = "validation-failed";
    public const string MalformedRequest = "malformed-request";
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string MethodNotAllowed = "method-not-allowed";
    public const string UnsupportedMediaType = "unsupported-media-type";
    public const string PayloadTooLarge = "payload-too-large";
    public const string ConflictVersion = "conflict-version";
    public const string IdempotencyInProgress = "idempotency-in-progress";
    public const string IdempotencyKeyReused = "idempotency-key-reused";
    public const string InternalError = "internal-error";

    /// <summary>Code for a response that left the pipeline without a body (unmatched route, 401, 415 ...).</summary>
    public static string FromStatus(int status) => status switch
    {
        400 => MalformedRequest,
        401 => Unauthenticated,
        403 => Forbidden,
        404 => NotFound,
        405 => MethodNotAllowed,
        413 => PayloadTooLarge,
        415 => UnsupportedMediaType,
        >= 500 => InternalError,
        _ => "error",
    };
}
