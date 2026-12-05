using System.Diagnostics;
using System.Text.Json;
using UniPlan.API.Common;
using UniPlan.Application.Common;

namespace UniPlan.API.Middleware;

/// <summary>
/// Centralized exception handling. Expected errors become consistent JSON with the right status code;
/// unexpected errors are logged and returned as a generic 500 without internal details.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client went away; nothing to send.
        }
        catch (AppException ex)
        {
            await WriteAsync(context, AppErrors.StatusOf(ex), AppErrors.ToError(ex));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteAsync(context, StatusCodes.Status500InternalServerError,
                new ApiError("SERVER_ERROR", "An unexpected error occurred. Please try again later."));
        }
    }

    internal static Task WriteAsync(HttpContext context, int status, ApiError error)
    {
        if (context.Response.HasStarted) return Task.CompletedTask;
        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        var body = new ApiErrorResponse(false, error, Activity.Current?.Id ?? context.TraceIdentifier);
        return context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonDefaults.Options));
    }
}

/// <summary>Maps expected application errors to HTTP status codes and the error envelope.</summary>
public static class AppErrors
{
    public static int StatusOf(AppException ex) => ex switch
    {
        RequestValidationException => StatusCodes.Status400BadRequest,
        AuthenticationFailedException => StatusCodes.Status401Unauthorized,
        ForbiddenException => StatusCodes.Status403Forbidden,
        NotFoundException => StatusCodes.Status404NotFound,
        ConflictException => StatusCodes.Status409Conflict,
        BusinessRuleException => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status400BadRequest
    };

    public static ApiError ToError(AppException ex) =>
        new(ex.Code, ex.Message, ex.Details, (ex as RequestValidationException)?.Errors);
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
