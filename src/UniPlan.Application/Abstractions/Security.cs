namespace UniPlan.Application.Abstractions;

public static class Roles
{
    public const string Student = "Student";
    public const string Admin = "Admin";
}

/// <summary>Identity account data needed by the application layer.</summary>
public sealed record AuthUser(Guid Id, string Email, string FullName, string Role);

public enum PasswordCheckResult
{
    Success,
    Invalid,
    LockedOut
}

public sealed record IdentityOperationResult(bool Succeeded, IReadOnlyList<string> Errors, Guid? UserId = null)
{
    public static IdentityOperationResult Ok(Guid? id = null) => new(true, Array.Empty<string>(), id);
    public static IdentityOperationResult Fail(IEnumerable<string> errors) => new(false, errors.ToList());
}

/// <summary>Wraps ASP.NET Core Identity so the application layer does not depend on it.</summary>
public interface IIdentityService
{
    Task<IdentityOperationResult> CreateUserAsync(string email, string password, string fullName, string role, CancellationToken ct = default);
    Task<AuthUser?> FindByEmailAsync(string email, CancellationToken ct = default);
    Task<AuthUser?> FindByIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Checks the password and applies the lockout policy.</summary>
    Task<PasswordCheckResult> CheckPasswordAsync(Guid userId, string password, CancellationToken ct = default);

    /// <summary>Sets a new password, rotates the security stamp (invalidating issued tokens) and clears lockout.</summary>
    Task<IdentityOperationResult> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default);

    Task<string> GetSecurityStampAsync(Guid userId, CancellationToken ct = default);
}

public sealed record AccessToken(string Token, string Jti, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(AuthUser user, string securityStamp);
    Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken ct = default);
}

/// <summary>Generates and hashes one-time codes and reset tokens. Plain values are never stored.</summary>
public interface IOneTimeCodeProtector
{
    /// <summary>Cryptographically random 6-digit code.</summary>
    string GenerateCode();

    string GenerateSalt();
    string HashCode(string code, string salt);
    bool VerifyCode(string code, string salt, string expectedHash);

    /// <summary>Random URL-safe token for the reset step.</summary>
    string GenerateResetToken();

    string HashResetToken(string token);
    bool VerifyResetToken(string token, string expectedHash);
}

public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody);

/// <summary>Queues an email for background delivery, so response time does not reveal whether an account exists.</summary>
public interface IEmailQueue
{
    /// <summary>False when no mail server is configured, so nothing could be delivered.</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    ValueTask EnqueueAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>Mail-server settings managed by an administrator from the website.</summary>
public interface IEmailSettingsService
{
    Task<DTOs.EmailSettingsDto> GetAsync(CancellationToken ct = default);
    Task<DTOs.EmailSettingsDto> SaveAsync(DTOs.UpdateEmailSettingsRequest request, CancellationToken ct = default);

    /// <summary>Removes the website settings, so appsettings / user-secrets are used again.</summary>
    Task<DTOs.EmailSettingsDto> ClearAsync(CancellationToken ct = default);
}
