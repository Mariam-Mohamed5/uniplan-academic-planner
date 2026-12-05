using System.Net;
using Microsoft.Extensions.Options;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;

namespace UniPlan.Application.Services;

public interface IPasswordResetService
{
    Task<MessageResponse> RequestCodeAsync(ForgotPasswordRequest request, CancellationToken ct = default);
    Task<VerifyOtpResponse> VerifyCodeAsync(VerifyOtpRequest request, CancellationToken ct = default);
    Task<MessageResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);
}

/// <summary>
/// Forgot-password flow with an emailed 6-digit OTP.
/// Public responses never reveal whether an email is registered; codes are stored hashed and never logged.
/// </summary>
public sealed class PasswordResetService(
    IIdentityService identity,
    IPasswordResetOtpRepository otps,
    IOneTimeCodeProtector protector,
    IEmailQueue email,
    IUnitOfWork uow,
    IClock clock,
    IOptions<PasswordResetOptions> options) : IPasswordResetService
{
    public const string GenericRequestMessage =
        "If an account exists for this email, a verification code has been sent. It expires in {0} minutes.";
    public const string EmailNotConfiguredMessage =
        "Password reset by email is not available yet. Please contact the administrator.";
    public const string InvalidCodeMessage = "The code is invalid or has expired.";
    public const string InvalidSessionMessage = "The reset session is invalid or has expired. Request a new code.";

    private readonly PasswordResetOptions _o = options.Value;

    public async Task<MessageResponse> RequestCodeAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new ForgotPasswordValidator(), request);
        // Same answer for every email address, so it reveals nothing about which accounts exist.
        if (!await email.IsAvailableAsync(ct))
            throw new BusinessRuleException("EMAIL_NOT_CONFIGURED", EmailNotConfiguredMessage);
        var generic = new MessageResponse(string.Format(GenericRequestMessage, _o.OtpLifetimeMinutes));

        var user = await identity.FindByEmailAsync(AuthService.Normalize(request.Email), ct);
        if (user is null) return generic;

        var now = clock.UtcNow;
        var latest = await otps.GetLatestAsync(user.Id, ct);
        if (latest is not null && (now - latest.CreatedAtUtc).TotalSeconds < _o.ResendCooldownSeconds) return generic;
        if (await otps.CountCreatedSinceAsync(user.Id, now.AddHours(-1), ct) >= _o.MaxRequestsPerHour) return generic;

        // Only the newest code is valid.
        foreach (var open in await otps.GetOpenAsync(user.Id, ct)) open.InvalidatedAtUtc = now;

        var code = protector.GenerateCode();
        var salt = protector.GenerateSalt();
        await otps.AddAsync(new PasswordResetOtp
        {
            UserId = user.Id,
            Salt = salt,
            CodeHash = protector.HashCode(code, salt),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(_o.OtpLifetimeMinutes)
        }, ct);
        await uow.SaveChangesAsync(ct);

        await email.EnqueueAsync(BuildEmail(user, code), ct);
        return generic;
    }

    public async Task<VerifyOtpResponse> VerifyCodeAsync(VerifyOtpRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new VerifyOtpValidator(), request);
        var now = clock.UtcNow;
        var user = await identity.FindByEmailAsync(AuthService.Normalize(request.Email), ct)
                   ?? throw new BusinessRuleException("INVALID_OTP", InvalidCodeMessage);

        var otp = await otps.GetLatestAsync(user.Id, ct);
        if (otp is null || !otp.IsUsable(now) || otp.FailedAttempts >= _o.MaxVerifyAttempts)
            throw new BusinessRuleException("INVALID_OTP", InvalidCodeMessage);

        if (!protector.VerifyCode(request.Otp, otp.Salt, otp.CodeHash))
        {
            var attempts = await otps.RegisterFailedAttemptAsync(otp.Id, ct);
            if (attempts >= _o.MaxVerifyAttempts)
            {
                otp.InvalidatedAtUtc = now;
                await uow.SaveChangesAsync(ct);
                throw new BusinessRuleException("OTP_ATTEMPTS_EXCEEDED", "Too many wrong codes. Request a new code.");
            }
            throw new BusinessRuleException("INVALID_OTP", InvalidCodeMessage);
        }

        var resetToken = protector.GenerateResetToken();
        otp.VerifiedAtUtc = now;
        otp.ResetTokenHash = protector.HashResetToken(resetToken);
        otp.ResetTokenExpiresAtUtc = now.AddMinutes(_o.ResetTokenLifetimeMinutes);
        await uow.SaveChangesAsync(ct);
        return new VerifyOtpResponse(resetToken, otp.ResetTokenExpiresAtUtc.Value);
    }

    public async Task<MessageResponse> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new ResetPasswordValidator(), request);
        var now = clock.UtcNow;
        var user = await identity.FindByEmailAsync(AuthService.Normalize(request.Email), ct)
                   ?? throw new BusinessRuleException("INVALID_RESET_SESSION", InvalidSessionMessage);

        var otp = await otps.GetLatestAsync(user.Id, ct);
        var valid = otp is { VerifiedAtUtc: not null, ConsumedAtUtc: null, InvalidatedAtUtc: null, ResetTokenHash: not null }
                    && otp.ResetTokenExpiresAtUtc > now
                    && protector.VerifyResetToken(request.ResetToken, otp.ResetTokenHash!);
        if (!valid) throw new BusinessRuleException("INVALID_RESET_SESSION", InvalidSessionMessage);

        // Mark the code as used first so it cannot be replayed even if the password change fails.
        otp!.ConsumedAtUtc = now;
        await uow.SaveChangesAsync(ct);

        var result = await identity.ResetPasswordAsync(user.Id, request.NewPassword, ct);
        if (!result.Succeeded)
            throw new RequestValidationException(new Dictionary<string, string[]> { ["newPassword"] = result.Errors.ToArray() });

        return new MessageResponse("Your password has been changed. Log in with your new password.");
    }

    private EmailMessage BuildEmail(AuthUser user, string code)
    {
        var name = WebUtility.HtmlEncode(user.FullName);
        var minutes = _o.OtpLifetimeMinutes;
        var text = $"Hello {user.FullName},\n\nYour UniPlan password reset code is {code}.\n" +
                   $"It expires in {minutes} minutes and can be used once.\n\n" +
                   "If you did not ask to reset your password, you can ignore this email.";
        var html = $"<p>Hello {name},</p><p>Your UniPlan password reset code is:</p>" +
                   $"<p style=\"font-size:24px;font-weight:700;letter-spacing:4px\">{code}</p>" +
                   $"<p>It expires in {minutes} minutes and can be used once.</p>" +
                   "<p>If you did not ask to reset your password, you can ignore this email.</p>";
        return new EmailMessage(user.Email, "Your UniPlan password reset code", text, html);
    }
}
