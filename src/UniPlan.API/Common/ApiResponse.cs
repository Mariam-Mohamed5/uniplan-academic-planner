namespace UniPlan.API.Common;

/// <summary>Envelope for every successful response: <c>{ "success": true, "data": ..., "message": null }</c>.</summary>
public sealed record ApiResponse<T>(bool Success, T? Data, string? Message = null);

public static class ApiResponse
{
    public static ApiResponse<T> Ok<T>(T data, string? message = null) => new(true, data, message);
}

/// <summary>
/// Envelope for every error: <c>{ "success": false, "error": { "code", "message", "details", "errors" }, "traceId" }</c>.
/// <c>errors</c> holds field validation messages; <c>details</c> holds rule data such as registration failures.
/// </summary>
public sealed record ApiErrorResponse(bool Success, ApiError Error, string? TraceId);

public sealed record ApiError(string Code, string Message, object? Details = null, IReadOnlyDictionary<string, string[]>? Errors = null);
