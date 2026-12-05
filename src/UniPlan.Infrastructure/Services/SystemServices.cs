using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UniPlan.Application.Abstractions;
using UniPlan.Infrastructure.Persistence;

namespace UniPlan.Infrastructure.Services;

public sealed class AcademicCalendarOptions
{
    public const string SectionName = "Academic";

    /// <summary>IANA or Windows time-zone id used to decide "today" for registration and drop periods.</summary>
    public string TimeZone { get; set; } = "Africa/Cairo";
}

internal sealed class SystemClock : IClock
{
    private readonly TimeZoneInfo _zone;

    public SystemClock(IOptions<AcademicCalendarOptions> options)
    {
        try { _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone); }
        catch (TimeZoneNotFoundException) { _zone = TimeZoneInfo.Utc; }
    }

    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zone));
}

/// <summary>Hourly removal of expired revoked tokens and old password-reset codes.</summary>
internal sealed class SecurityCleanupService(IServiceScopeFactory scopes, ILogger<SecurityCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<UniPlanDbContext>();
                var now = DateTime.UtcNow;
                var tokens = await db.RevokedTokens.Where(t => t.ExpiresAtUtc < now).ExecuteDeleteAsync(stoppingToken);
                var otps = await db.PasswordResetOtps.Where(o => o.CreatedAtUtc < now.AddDays(-1)).ExecuteDeleteAsync(stoppingToken);
                if (tokens + otps > 0) logger.LogInformation("Removed {Tokens} expired tokens and {Otps} old reset codes.", tokens, otps);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Security cleanup failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
