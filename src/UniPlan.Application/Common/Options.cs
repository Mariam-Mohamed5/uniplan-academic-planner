namespace UniPlan.Application.Common;

/// <summary>Forgot-password OTP policy. Bound from configuration section "PasswordReset".</summary>
public sealed class PasswordResetOptions
{
    public const string SectionName = "PasswordReset";

    public int OtpLifetimeMinutes { get; set; } = 5;
    public int MaxVerifyAttempts { get; set; } = 5;
    public int ResendCooldownSeconds { get; set; } = 60;
    public int MaxRequestsPerHour { get; set; } = 5;
    public int ResetTokenLifetimeMinutes { get; set; } = 10;
}
