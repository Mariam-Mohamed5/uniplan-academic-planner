using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UniPlan.API.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Services;

namespace UniPlan.API.Controllers;

/// <summary>Sign-up, login, logout and forgot-password (email OTP).</summary>
[Route("api/v1/auth")]
[Tags("Auth")]
public sealed class AuthController(IAuthService auth, IPasswordResetService passwordReset) : ApiControllerBase
{
    /// <summary>Creates a Student account. Admin accounts cannot be created here.</summary>
    /// <response code="201">Account created.</response>
    /// <response code="409">EMAIL_TAKEN.</response>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Register(RegisterStudentRequest request, CancellationToken ct) => Run(async () =>
        CreatedData(await auth.RegisterStudentAsync(request, ct)));

    /// <summary>Logs in and returns a JWT access token. Send it as <c>Authorization: Bearer &lt;token&gt;</c>.</summary>
    /// <remarks>Five wrong passwords lock the account for 15 minutes.</remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    public Task<IActionResult> Login(LoginRequest request, CancellationToken ct) => Run(async () =>
        OkData(await auth.LoginAsync(request, ct)));

    /// <summary>Revokes the current access token (it stops working immediately).</summary>
    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status200OK)]
    public Task<IActionResult> Logout(CancellationToken ct) => Run(async () =>
    {
        await auth.LogoutAsync(TokenId, TokenExpiresAtUtc, ct);
        return OkData(new MessageResponse("Logged out."));
    });

    /// <summary>Returns the signed-in account.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status200OK)]
    public Task<IActionResult> Me(CancellationToken ct) => Run(async () => OkData(await auth.GetCurrentUserAsync(UserId, ct)));

    /// <summary>Step 1 of forgot password: emails a 6-digit code valid for 5 minutes.</summary>
    /// <remarks>The answer is identical whether or not the email is registered. Repeated requests are throttled.</remarks>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status202Accepted)]
    public Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct) => Run(async () =>
        StatusCode(StatusCodes.Status202Accepted, ApiResponse.Ok(await passwordReset.RequestCodeAsync(request, ct))));

    /// <summary>Sends a new code (the previous one stops working). Same throttling as forgot-password.</summary>
    [HttpPost("resend-otp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status202Accepted)]
    public Task<IActionResult> ResendOtp(ForgotPasswordRequest request, CancellationToken ct) => ForgotPassword(request, ct);

    /// <summary>Step 2: checks the code and returns a single-use reset token.</summary>
    /// <response code="422">INVALID_OTP or OTP_ATTEMPTS_EXCEEDED (after 5 wrong codes).</response>
    [HttpPost("verify-otp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    [ProducesResponseType(typeof(ApiResponse<VerifyOtpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> VerifyOtp(VerifyOtpRequest request, CancellationToken ct) => Run(async () =>
        OkData(await passwordReset.VerifyCodeAsync(request, ct)));

    /// <summary>Step 3: sets the new password. All existing sessions of the account are signed out.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    [ProducesResponseType(typeof(ApiResponse<MessageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct) => Run(async () =>
        OkData(await passwordReset.ResetPasswordAsync(request, ct)));
}
