using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using UniPlan.Application.Abstractions;
using UniPlan.Domain.Entities;
using UniPlan.Infrastructure.Identity;
using UniPlan.Infrastructure.Persistence;

namespace UniPlan.Infrastructure.Security;

/// <summary>Bound from configuration section "Jwt". The signing key must come from a secret store or environment variable.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "UniPlan";
    public string Audience { get; set; } = "UniPlan.Frontend";

    /// <summary>HMAC-SHA256 key, at least 32 bytes. Set with the Jwt__SigningKey environment variable.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 60;

    public SymmetricSecurityKey GetKey()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes. Set it with the Jwt__SigningKey environment variable.");
        return new SymmetricSecurityKey(bytes);
    }
}

/// <summary>Claim names used in UniPlan access tokens.</summary>
public static class UniPlanClaims
{
    public const string Subject = JwtRegisteredClaimNames.Sub;
    public const string Jti = JwtRegisteredClaimNames.Jti;
    public const string Email = JwtRegisteredClaimNames.Email;
    public const string Name = "name";
    public const string Role = "role";
    public const string SecurityStamp = "sstamp";
}

internal sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock, UniPlanDbContext db, IMemoryCache cache) : ITokenService
{
    public AccessToken CreateAccessToken(AuthUser user, string securityStamp)
    {
        var o = options.Value;
        var now = clock.UtcNow;
        var expires = now.AddMinutes(o.AccessTokenMinutes);
        var jti = Guid.NewGuid().ToString("N");

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(o.GetKey(), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(UniPlanClaims.Subject, user.Id.ToString()),
                new Claim(UniPlanClaims.Jti, jti),
                new Claim(UniPlanClaims.Email, user.Email),
                new Claim(UniPlanClaims.Name, user.FullName),
                new Claim(UniPlanClaims.Role, user.Role),
                new Claim(UniPlanClaims.SecurityStamp, securityStamp)
            })
        };
        return new AccessToken(new JsonWebTokenHandler().CreateToken(descriptor), jti, expires);
    }

    public async Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        if (!await db.RevokedTokens.AnyAsync(t => t.Jti == jti, ct))
        {
            db.RevokedTokens.Add(new RevokedToken { Jti = jti, ExpiresAtUtc = expiresAtUtc });
            await db.SaveChangesAsync(ct);
        }
        cache.Set(TokenValidator.RevokedCacheKey(jti), true, expiresAtUtc);
    }
}

/// <summary>
/// Runs on every authenticated request: rejects tokens revoked by logout and tokens issued
/// before a password reset (security stamp changed). Results are cached briefly.
/// </summary>
public sealed class TokenValidator(UniPlanDbContext db, IMemoryCache cache, Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> users)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public static string RevokedCacheKey(string jti) => "jwt:revoked:" + jti;
    public static string StampCacheKey(Guid userId) => "jwt:stamp:" + userId.ToString("N");

    public async Task<bool> IsValidAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var jti = principal.FindFirstValue(UniPlanClaims.Jti);
        var sub = principal.FindFirstValue(UniPlanClaims.Subject);
        var stamp = principal.FindFirstValue(UniPlanClaims.SecurityStamp);
        if (jti is null || stamp is null || !Guid.TryParse(sub, out var userId)) return false;

        var revoked = await cache.GetOrCreateAsync(RevokedCacheKey(jti), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheFor;
            return await db.RevokedTokens.AsNoTracking().AnyAsync(t => t.Jti == jti, ct);
        });
        if (revoked) return false;

        var current = await cache.GetOrCreateAsync(StampCacheKey(userId), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheFor;
            var user = await users.FindByIdAsync(userId.ToString());
            return user?.SecurityStamp;
        });
        return current is not null && string.Equals(current, stamp, StringComparison.Ordinal);
    }
}
