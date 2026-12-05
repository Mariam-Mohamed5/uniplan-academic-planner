namespace UniPlan.Application.DTOs;

/// <summary>Public student sign-up. Admin accounts can never be created here.</summary>
/// <param name="FullName">Student's full name. Example: Nour Ali</param>
/// <param name="Email">University email. Example: student@uni.edu</param>
/// <param name="Password">At least 8 characters with upper-case, lower-case and a digit. Example: Student@2026</param>
/// <param name="ConfirmPassword">Must equal Password.</param>
public sealed record RegisterStudentRequest(string FullName, string Email, string Password, string ConfirmPassword);

/// <param name="Email">Example: nour@uni.edu</param>
/// <param name="Password">Example: Student@2026</param>
/// <param name="Portal">"student" (default) or "staff". A role that does not match the portal is rejected like a wrong password.</param>
public sealed record LoginRequest(string Email, string Password, string? Portal = null);

public sealed record UserDto(Guid Id, string FullName, string Email, string Role);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc, UserDto User);

public sealed record MessageResponse(string Message);

/// <param name="Email">Registered email address. The response is the same whether or not it exists.</param>
public sealed record ForgotPasswordRequest(string Email);

/// <param name="Email">Email the code was sent to.</param>
/// <param name="Otp">6-digit code from the email. Example: 482913</param>
public sealed record VerifyOtpRequest(string Email, string Otp);

/// <param name="ResetToken">Single-use token that authorizes the password change.</param>
public sealed record VerifyOtpResponse(string ResetToken, DateTime ExpiresAtUtc);

public sealed record ResetPasswordRequest(string Email, string ResetToken, string NewPassword, string ConfirmPassword);

/// <summary>Creates another administrator. Only callable by an Admin.</summary>
public sealed record CreateAdminRequest(string FullName, string Email, string Password);
