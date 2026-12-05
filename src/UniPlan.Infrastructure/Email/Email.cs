using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using UniPlan.Application.Abstractions;
using UniPlan.Application.Common;
using UniPlan.Application.DTOs;
using UniPlan.Application.Validation;
using UniPlan.Domain.Entities;
using UniPlan.Infrastructure.Persistence;
using UniPlan.Infrastructure.Security;

namespace UniPlan.Infrastructure.Email;

/// <summary>
/// SMTP settings. Normally set by an administrator on the website (stored in the database, password encrypted).
/// Can also come from configuration section "Email" (appsettings / user-secrets / environment variables).
/// Gmail: Host smtp.gmail.com, Port 587, Security StartTls, Username = Gmail address, Password = Google App Password.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public bool Enabled { get; set; } = true;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;

    /// <summary>None, StartTls, SslOnConnect or Auto.</summary>
    public string Security { get; set; } = "StartTls";

    public string? Username { get; set; }
    public string? Password { get; set; }

    /// <summary>Sender address. Defaults to <see cref="Username"/> (Gmail requires the account's own address).</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "UniPlan";

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(SenderAddress);

    public string? SenderAddress => string.IsNullOrWhiteSpace(FromAddress) ? Username : FromAddress;
}

/// <summary>
/// Source of the mail settings in effect: the website settings (database) when present, otherwise configuration.
/// Cached in memory and refreshed whenever an administrator saves new settings.
/// </summary>
public sealed class EmailConfiguration(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> fileOptions,
    IOptions<SecurityOptions> security,
    IClock clock,
    ILogger<EmailConfiguration> logger) : IEmailSettingsService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (EmailOptions Options, EmailSettings? Row)? _cache;

    public async Task<EmailOptions> GetEffectiveAsync(CancellationToken ct = default) => (await LoadAsync(ct)).Options;

    public async Task<EmailSettingsDto> GetAsync(CancellationToken ct = default)
    {
        var (o, row) = await LoadAsync(ct);
        var source = row is not null ? "website" : o.IsConfigured ? "appsettings" : "none";
        return new EmailSettingsDto(o.IsConfigured, source, NullIfEmpty(o.Host), o.Port, o.Security, o.Username,
            o.FromAddress, o.FromName, !string.IsNullOrEmpty(o.Password), row?.UpdatedAtUtc);
    }

    public async Task<EmailSettingsDto> SaveAsync(UpdateEmailSettingsRequest request, CancellationToken ct = default)
    {
        ValidationGuard.Ensure(new UpdateEmailSettingsValidator(), request);
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<UniPlanDbContext>();
            var row = await db.EmailSettings.FirstOrDefaultAsync(e => e.Id == EmailSettings.SingletonId, ct);
            if (row is null)
            {
                row = new EmailSettings();
                db.EmailSettings.Add(row);
            }
            row.Host = request.Host.Trim();
            row.Port = request.Port;
            row.Security = request.Security.Trim();
            row.Username = NullIfEmpty(request.Username?.Trim());
            row.FromAddress = NullIfEmpty(request.FromAddress?.Trim());
            row.FromName = string.IsNullOrWhiteSpace(request.FromName) ? "UniPlan" : request.FromName.Trim();
            if (!string.IsNullOrEmpty(request.Password))
                // Google shows App Passwords in groups of 4 letters; the spaces are not part of the password.
                row.ProtectedPassword = Protect(request.Host.Contains("gmail", StringComparison.OrdinalIgnoreCase)
                    ? request.Password.Replace(" ", string.Empty) : request.Password);
            row.UpdatedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        Invalidate();
        logger.LogInformation("Email settings updated from the website (host {Host}).", request.Host.Trim());
        return await GetAsync(ct);
    }

    public async Task<EmailSettingsDto> ClearAsync(CancellationToken ct = default)
    {
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<UniPlanDbContext>();
            await db.EmailSettings.Where(e => e.Id == EmailSettings.SingletonId).ExecuteDeleteAsync(ct);
        }
        Invalidate();
        return await GetAsync(ct);
    }

    public void Invalidate() => _cache = null;

    private async Task<(EmailOptions Options, EmailSettings? Row)> LoadAsync(CancellationToken ct)
    {
        if (_cache is { } hit) return hit;
        await _gate.WaitAsync(ct);
        try
        {
            if (_cache is { } again) return again;
            EmailSettings? row;
            using (var scope = scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<UniPlanDbContext>();
                row = await db.EmailSettings.AsNoTracking().FirstOrDefaultAsync(e => e.Id == EmailSettings.SingletonId, ct);
            }
            var options = row is null ? fileOptions.Value : FromRow(row);
            _cache = (options, row);
            return _cache.Value;
        }
        finally
        {
            _gate.Release();
        }
    }

    private EmailOptions FromRow(EmailSettings row) => new()
    {
        Enabled = true,
        Host = row.Host,
        Port = row.Port,
        Security = row.Security,
        Username = row.Username,
        Password = row.ProtectedPassword is null ? null : Unprotect(row.ProtectedPassword),
        FromAddress = row.FromAddress,
        FromName = row.FromName
    };

    // ---- AES-GCM with a key derived from the server secret (Security:OtpPepper) ----

    private byte[] Key() => SHA256.HashData(Encoding.UTF8.GetBytes(security.Value.OtpPepper + "|uniplan-email-settings"));

    private string Protect(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(Key(), 16)) aes.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    private string? Unprotect(string stored)
    {
        try
        {
            var all = Convert.FromBase64String(stored);
            var nonce = all[..12];
            var tag = all[12..28];
            var cipher = all[28..];
            var plain = new byte[cipher.Length];
            using (var aes = new AesGcm(Key(), 16)) aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            logger.LogWarning("The stored email password cannot be read (was Security:OtpPepper changed?). Save it again on the website.");
            return null;
        }
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

/// <summary>Sends one email through SMTP (MailKit). Used by the background dispatcher and the admin test endpoint.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

internal sealed class SmtpEmailSender(EmailConfiguration configuration) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var o = await configuration.GetEffectiveAsync(ct);
        if (!o.IsConfigured)
            throw new InvalidOperationException("Email is not set up. An administrator can set it on the 'Semester and rules' page.");

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.SenderAddress!));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();

        var mode = Enum.TryParse<SecureSocketOptions>(o.Security, true, out var s) ? s : SecureSocketOptions.StartTls;
        using var client = new SmtpClient { Timeout = 20000 };
        await client.ConnectAsync(o.Host, o.Port, mode, ct);
        if (!string.IsNullOrEmpty(o.Username) && !string.IsNullOrEmpty(o.Password))
            await client.AuthenticateAsync(o.Username, o.Password, ct);
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}

internal sealed class BackgroundEmailQueue(EmailConfiguration configuration) : IEmailQueue
{
    private readonly Channel<EmailMessage> _channel =
        Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });

    public ChannelReader<EmailMessage> Reader => _channel.Reader;

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default) => (await configuration.GetEffectiveAsync(ct)).IsConfigured;

    public ValueTask EnqueueAsync(EmailMessage message, CancellationToken ct = default) => _channel.Writer.WriteAsync(message, ct);
}

/// <summary>
/// Sends queued emails in the background, so the forgot-password answer takes the same time for every email.
/// Logs only the masked recipient and the error type – never the subject, body or code.
/// </summary>
internal sealed class EmailDispatcher(BackgroundEmailQueue queue, IEmailSender sender, EmailConfiguration configuration, ILogger<EmailDispatcher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!(await configuration.GetEffectiveAsync(stoppingToken)).IsConfigured)
                logger.LogWarning("Email is not set up yet: password-reset codes cannot be sent. Log in as admin and fill in 'Email for password reset codes' on the 'Semester and rules' page.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Email settings could not be read at startup (database not ready yet).");
        }

        await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(message, stoppingToken);
                logger.LogInformation("Email sent to {Recipient}.", Mask(message.To));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Email to {Recipient} failed: {ErrorType}: {Error}", Mask(message.To), ex.GetType().Name, ex.Message);
            }
        }
    }

    internal static string Mask(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" + email[Math.Max(0, at)..] : email[0] + "***" + email[at..];
    }
}
