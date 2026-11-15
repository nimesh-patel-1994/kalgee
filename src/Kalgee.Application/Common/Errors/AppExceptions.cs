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
}

public sealed class ConflictException : AppException
{
    public ConflictException(string code, string message)
        : base(code, message)
    {
    }
}

public sealed class BusinessRuleException : AppException
{
    public BusinessRuleException(string code, string message)
        : base(code, message)
    {
    }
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
