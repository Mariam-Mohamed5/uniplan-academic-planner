using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Services;
using Xunit;

namespace UniPlan.Application.Tests;

public class PasswordResetServiceTests
{
    private readonly TestWorld _w = new();

    public PasswordResetServiceTests() => _w.AddStudent("nour@uni.edu", 1, null);

    [Fact]
    public async Task Unknown_email_gets_the_same_answer_and_no_email()
    {
        var svc = _w.PasswordReset();
        var known = await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        var unknown = await svc.RequestCodeAsync(new ForgotPasswordRequest("nobody@uni.edu"));
        Assert.Equal(known.Message, unknown.Message);
        Assert.Single(_w.Email.Sent);
    }

    [Fact]
    public async Task Missing_mail_server_gives_a_clear_error_for_every_address()
    {
        _w.Email.IsAvailable = false;
        var svc = _w.PasswordReset();
        var a = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu")));
        var b = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.RequestCodeAsync(new ForgotPasswordRequest("nobody@uni.edu")));
        Assert.Equal("EMAIL_NOT_CONFIGURED", a.Code);
        Assert.Equal(a.Message, b.Message);
        Assert.Empty(_w.Db.Otps);
    }

    [Fact]
    public async Task Otp_is_stored_hashed_never_plain()
    {
        _w.Protector.NextCode = "654321";
        await _w.PasswordReset().RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        var otp = Assert.Single(_w.Db.Otps);
        Assert.DoesNotContain("654321", otp.CodeHash);
        Assert.Contains("654321", _w.Email.Sent[0].TextBody);
        Assert.Equal(otp.CreatedAtUtc.AddMinutes(5), otp.ExpiresAtUtc);
    }

    [Fact]
    public async Task Full_flow_changes_the_password_once()
    {
        var svc = _w.PasswordReset();
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        var verified = await svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "123456"));
        await svc.ResetPasswordAsync(new ResetPasswordRequest("nour@uni.edu", verified.ResetToken, "NewPassw0rd", "NewPassw0rd"));
        Assert.Equal(1, _w.Identity.Resets);

        // Reuse of the same reset session and of the same code fails.
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            svc.ResetPasswordAsync(new ResetPasswordRequest("nour@uni.edu", verified.ResetToken, "Other1Pass", "Other1Pass")));
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "123456")));
        Assert.Equal(1, _w.Identity.Resets);
    }

    [Fact]
    public async Task Expired_code_is_rejected()
    {
        var svc = _w.PasswordReset();
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        _w.Clock.UtcNow = _w.Clock.UtcNow.AddMinutes(5).AddSeconds(1);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "123456")));
        Assert.Equal(PasswordResetService.InvalidCodeMessage, ex.Message);
    }

    [Fact]
    public async Task Attempts_are_limited()
    {
        var svc = _w.PasswordReset();
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        for (var i = 0; i < 4; i++)
            await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "000000")));
        var last = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "000000")));
        Assert.Equal("OTP_ATTEMPTS_EXCEEDED", last.Code);

        // Even the right code no longer works.
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "123456")));
    }

    [Fact]
    public async Task Resend_is_rate_limited_and_invalidates_the_old_code()
    {
        var svc = _w.PasswordReset();
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu")); // within cooldown: ignored
        Assert.Single(_w.Email.Sent);

        _w.Clock.UtcNow = _w.Clock.UtcNow.AddSeconds(61);
        _w.Protector.NextCode = "999999";
        await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
        Assert.Equal(2, _w.Email.Sent.Count);
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "123456")));
        Assert.NotNull(await svc.VerifyCodeAsync(new VerifyOtpRequest("nour@uni.edu", "999999")));
    }

    [Fact]
    public async Task Hourly_cap_stops_further_emails()
    {
        var svc = _w.PasswordReset();
        for (var i = 0; i < 8; i++)
        {
            await svc.RequestCodeAsync(new ForgotPasswordRequest("nour@uni.edu"));
            _w.Clock.UtcNow = _w.Clock.UtcNow.AddSeconds(61);
        }
        Assert.Equal(5, _w.Email.Sent.Count);
    }
}
