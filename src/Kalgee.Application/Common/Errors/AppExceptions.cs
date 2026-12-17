namespace Kalgee.Application.Common.Errors;

/// <summary>Base of the typed errors that the global handler maps to problem details (SD-107).</summary>
public abstract class AppException : Exception
{
    protected AppException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Machine code, the last part of <c>urn:kalgee:problem:&lt;code&gt;</c>.</summary>
    public string Code { get; }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message = "The resource was not found.")
        : base("not-found", message)
    {
    }

    /// <summary>A 404 with its own code, for example `share-link-invalid`.</summary>
    public NotFoundException(string code, string message)
        : base(code, message)
    {
    }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string code, string message)
        : base(code, message)
    {
    }

    /// <summary>Sent as <c>Retry-After</c> when the client may simply try again (<c>stock-busy</c>).</summary>
    public int? RetryAfterSeconds { get; init; }
}

public sealed class BusinessRuleException : AppException
{
    public BusinessRuleException(string code, string message, IReadOnlyDictionary<string, string[]>? errors = null)
        : base(code, message)
    {
        Errors = errors;
    }

    /// <summary>What was refused, when the rule can name it.</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    /// <summary>Further problem members the contract names for this code.</summary>
    public IReadOnlyDictionary<string, object>? Extensions { get; init; }
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "You are not allowed to do this.")
        : base("forbidden", message)
    {
    }
}

public sealed class ValidationFailedException : AppException
{
    public ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
        : base("validation-failed", "One or more fields are invalid.")
    {
        Errors = errors;
    }

    public ValidationFailedException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] })
    {
    }

    /// <summary>A 400 the contract names with its own code, for example <c>duplicate-item</c>.</summary>
    public ValidationFailedException(string code, string field, string message)
        : base(code, "One or more fields are invalid.")
    {
        Errors = new Dictionary<string, string[]> { [field] = [message] };
    }

    /// <summary>Field path to messages.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

/// <summary>A tenant table was queried or written with no tenant in the context: fail closed (SD-105).</summary>
public sealed class TenantContextMissingException : InvalidOperationException
{
    public TenantContextMissingException()
        : base("No tenant in the current context.")
    {
    }
}

/// <summary>An entity of another company was modified or deleted: refused by the write guard (SD-105).</summary>
public sealed class CrossTenantWriteException : InvalidOperationException
{
    public CrossTenantWriteException()
        : base("Write refused: the entity belongs to another company.")
    {
    }
}

/// <summary>Not signed in, wrong credentials or an ended session: 401 with its own code.</summary>
public sealed class UnauthenticatedException : AppException
{
    public UnauthenticatedException(string code, string message)
        : base(code, message)
    {
    }
}

/// <summary>Refused although signed in or correctly identified: 403 with its own code (for example <c>account-inactive</c>).</summary>
public sealed class AccessRefusedException : AppException
{
    public AccessRefusedException(string code, string message)
        : base(code, message)
    {
    }
}

/// <summary>A request that is well-formed but cannot be used: 400 with its own code (for example <c>invalid-reset-token</c>).</summary>
public sealed class InvalidRequestException : AppException
{
    public InvalidRequestException(string code, string message)
        : base(code, message)
    {
    }
}

/// <summary>Throttled or locked: 429 with a <c>Retry-After</c> header.</summary>
public sealed class TooManyRequestsException : AppException
{
    public TooManyRequestsException(string code, string message, int retryAfterSeconds)
        : base(code, message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }

    public int RetryAfterSeconds { get; }
}

/// <summary>The payment gateway failed or did not answer: 502 <c>payment-gateway-error</c>; nothing was stored.</summary>
public sealed class PaymentGatewayException : AppException
{
    public PaymentGatewayException(string message)
        : base("payment-gateway-error", message)
    {
    }
}

/// <summary>An upload over the size limit: 413 with the limit in <c>maxBytes</c>.</summary>
public sealed class PayloadTooLargeException : AppException
{
    public PayloadTooLargeException(long maxBytes)
        : base("payload-too-large", $"The file is larger than {maxBytes} bytes.")
    {
        MaxBytes = maxBytes;
    }

    public long MaxBytes { get; }
}

/// <summary>A file whose content is not an accepted type: 415.</summary>
public sealed class UnsupportedFileTypeException : AppException
{
    public UnsupportedFileTypeException(string message)
        : base("unsupported-media-type", message)
    {
    }
}
