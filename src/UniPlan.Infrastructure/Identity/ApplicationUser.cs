using Microsoft.AspNetCore.Identity;

namespace UniPlan.Infrastructure.Identity;

/// <summary>Identity account (AspNetUsers). Passwords are hashed by ASP.NET Core Identity (PBKDF2).</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}
