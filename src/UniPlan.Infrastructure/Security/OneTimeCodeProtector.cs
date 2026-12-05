using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using UniPlan.Application.Abstractions;

namespace UniPlan.Infrastructure.Security;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Server-side secret mixed into OTP hashes (HMAC key). Set with Security__OtpPepper; at least 32 characters.</summary>
    public string OtpPepper { get; set; } = string.Empty;
}

/// <summary>
/// OTPs: cryptographically random 6 digits; stored as HMAC-SHA256(pepper, salt:code).
/// A leaked database alone does not allow offline guessing of the 10^6 codes without the pepper.
/// </summary>
internal sealed class OneTimeCodeProtector : IOneTimeCodeProtector
{
    private readonly byte[] _key;

    public OneTimeCodeProtector(IOptions<SecurityOptions> options)
    {
        var pepper = options.Value.OtpPepper;
        if (string.IsNullOrEmpty(pepper) || pepper.Length < 32)
            throw new InvalidOperationException("Security:OtpPepper must be at least 32 characters. Set it with the Security__OtpPepper environment variable.");
        _key = Encoding.UTF8.GetBytes(pepper);
    }

    public string GenerateCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public string GenerateSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

    public string HashCode(string code, string salt) => Mac("otp:" + salt + ":" + code);

    public bool VerifyCode(string code, string salt, string expectedHash) => FixedEquals(HashCode(code, salt), expectedHash);

    public string GenerateResetToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public string HashResetToken(string token) => Mac("reset:" + token);

    public bool VerifyResetToken(string token, string expectedHash) => FixedEquals(HashResetToken(token), expectedHash);

    private string Mac(string value) => Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value)));

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
