namespace UniPlan.Application.Common;

/// <summary>Base type for expected, client-facing errors. The API maps each type to an HTTP status code.</summary>
public abstract class AppException : Exception
{
    protected AppException(string code, string message, object? details = null) : base(message)
    {
        Code = code;
        Details = details;
    }

    /// <summary>Stable, machine-readable error code (e.g. REGISTRATION_REJECTED).</summary>
    public string Code { get; }

    /// <summary>Optional extra data that is safe to return to the client.</summary>
    public object? Details { get; }
}

/// <summary>404 – the resource does not exist or is not visible to the caller.</summary>
public sealed class NotFoundException(string message) : AppException("NOT_FOUND", message);

/// <summary>400 – request fields are invalid.</summary>
public sealed class RequestValidationException : AppException
{
    public RequestValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("VALIDATION_FAILED", errors.Values.SelectMany(v => v).FirstOrDefault() ?? "One or more fields are invalid.")
    {
        Errors = errors;
    }

    public RequestValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = new[] { message } })
    {
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

/// <summary>422 – the request is well-formed but breaks a business rule.</summary>
public sealed class BusinessRuleException(string code, string message, object? details = null)
    : AppException(code, message, details);

/// <summary>409 – conflicts with the current state (duplicate, needs confirmation, concurrent change).</summary>
public sealed class ConflictException(string code, string message, object? details = null)
    : AppException(code, message, details);

/// <summary>401 – authentication failed.</summary>
public sealed class AuthenticationFailedException(string code, string message)
    : AppException(code, message);

/// <summary>403 – authenticated but not allowed.</summary>
public sealed class ForbiddenException(string message)
    : AppException("FORBIDDEN", message);
