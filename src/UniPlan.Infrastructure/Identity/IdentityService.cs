using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using UniPlan.Application.Abstractions;
using UniPlan.Infrastructure.Security;

namespace UniPlan.Infrastructure.Identity;

internal sealed class IdentityService(UserManager<ApplicationUser> users, IClock clock, IMemoryCache cache) : IIdentityService
{
    public async Task<IdentityOperationResult> CreateUserAsync(string email, string password, string fullName, string role, CancellationToken ct = default)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            CreatedAtUtc = clock.UtcNow
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) return IdentityOperationResult.Fail(created.Errors.Select(e => e.Description));

        var inRole = await users.AddToRoleAsync(user, role);
        return inRole.Succeeded
            ? IdentityOperationResult.Ok(user.Id)
            : IdentityOperationResult.Fail(inRole.Errors.Select(e => e.Description));
    }

    public async Task<AuthUser?> FindByEmailAsync(string email, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(email);
        return user is null ? null : await ToAuthUserAsync(user);
    }

    public async Task<AuthUser?> FindByIdAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : await ToAuthUserAsync(user);
    }

    public async Task<PasswordCheckResult> CheckPasswordAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return PasswordCheckResult.Invalid;
        if (await users.IsLockedOutAsync(user)) return PasswordCheckResult.LockedOut;

        if (await users.CheckPasswordAsync(user, password))
        {
            await users.ResetAccessFailedCountAsync(user);
            return PasswordCheckResult.Success;
        }

        await users.AccessFailedAsync(user);
        return await users.IsLockedOutAsync(user) ? PasswordCheckResult.LockedOut : PasswordCheckResult.Invalid;
    }

    public async Task<IdentityOperationResult> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return IdentityOperationResult.Fail(new[] { "Account not found." });

        // ResetPasswordAsync validates the password policy and rotates the security stamp,
        // which invalidates every access token issued before the reset.
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded) return IdentityOperationResult.Fail(result.Errors.Select(e => e.Description));

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        cache.Remove(TokenValidator.StampCacheKey(userId));
        return IdentityOperationResult.Ok(userId);
    }

    public async Task<string> GetSecurityStampAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException("User not found.");
        return await users.GetSecurityStampAsync(user);
    }

    private async Task<AuthUser> ToAuthUserAsync(ApplicationUser user)
    {
        var roles = await users.GetRolesAsync(user);
        var role = roles.Contains(Roles.Admin) ? Roles.Admin : Roles.Student;
        return new AuthUser(user.Id, user.Email ?? string.Empty, user.FullName, role);
    }
}
