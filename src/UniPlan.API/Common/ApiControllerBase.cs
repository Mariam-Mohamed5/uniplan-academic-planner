using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using UniPlan.API.Middleware;
using UniPlan.Application.Common;
using UniPlan.Infrastructure.Security;

namespace UniPlan.API.Common;

[ApiController]
[Produces("application/json")]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Identity user id from the access token ("sub").</summary>
    protected Guid UserId =>
        Guid.TryParse(User.FindFirstValue(UniPlanClaims.Subject), out var id)
            ? id
            : throw new AuthenticationFailedException("INVALID_TOKEN", "The access token is invalid.");

    protected string TokenId => User.FindFirstValue(UniPlanClaims.Jti)
                                ?? throw new AuthenticationFailedException("INVALID_TOKEN", "The access token is invalid.");

    protected DateTime TokenExpiresAtUtc =>
        long.TryParse(User.FindFirstValue("exp"), out var exp)
            ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime
            : DateTime.UtcNow.AddHours(1);

    /// <summary>
    /// Runs an action and turns expected errors (validation, duplicate email, rejected registration, ...) into the
    /// JSON error envelope right here. Handling them inside the controller means the Visual Studio debugger does not
    /// stop on them as "user-unhandled" exceptions; unexpected errors still reach the global middleware.
    /// </summary>
    protected async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (AppException ex)
        {
            return StatusCode(AppErrors.StatusOf(ex),
                new ApiErrorResponse(false, AppErrors.ToError(ex), System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier));
        }
    }

    protected OkObjectResult OkData<T>(T data, string? message = null) => Ok(ApiResponse.Ok(data, message));

    protected ObjectResult CreatedData<T>(T data, string? message = null) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(data, message));
}
