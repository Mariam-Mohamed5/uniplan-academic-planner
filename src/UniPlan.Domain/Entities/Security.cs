namespace UniPlan.Domain.Entities;

/// <summary>
/// A password-reset one-time code. Only a salted HMAC of the code is stored, never the code itself.
/// After a successful OTP check a short-lived reset token (also stored hashed) allows one password change.
/// </summary>
public class PasswordResetOtp
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    public string? ResetTokenHash { get; set; }
    public DateTime? ResetTokenExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public DateTime? InvalidatedAtUtc { get; set; }

    public bool IsUsable(DateTime nowUtc) =>
        ConsumedAtUtc is null && InvalidatedAtUtc is null && VerifiedAtUtc is null && nowUtc < ExpiresAtUtc;
}

/// <summary>Access tokens revoked by logout, kept until they would expire anyway.</summary>
public class RevokedToken
{
    public int Id { get; set; }
    public string Jti { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
}

/// <summary>
/// Mail server used to send password-reset codes, set by an administrator from the website.
/// The password is stored encrypted (AES-GCM, key derived from the server secret), never in plain text.
/// </summary>
public class EmailSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Security { get; set; } = "StartTls";
    public string? Username { get; set; }
    public string? ProtectedPassword { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "UniPlan";
    public DateTime UpdatedAtUtc { get; set; }
}
