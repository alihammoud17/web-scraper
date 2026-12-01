using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Scraper.Api.Auth;

/// <summary>
/// How the API signs and checks its own tokens (ADR 0008): HS256 with <c>Jwt__SigningKey</c>, a fixed issuer and
/// audience, a 60-minute lifetime and 30 s of clock skew. A missing key, or one shorter than 32 bytes (HS256 needs
/// 256 bits), stops the host at startup.
/// </summary>
public sealed class JwtSettings
{
    public const string Issuer = "scraper-api";
    public const string Audience = "scraper-api";
    public const string RoleClaim = "role";
    public const string NameClaim = "name";
    public const int MinKeyBytes = 32;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private JwtSettings(SymmetricSecurityKey signingKey) => SigningKey = signingKey;

    public SymmetricSecurityKey SigningKey { get; }

    public static JwtSettings FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return FromKey(configuration["Jwt:SigningKey"]);
    }

    public static JwtSettings FromKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Jwt__SigningKey is not set.");
        }
        var bytes = Encoding.UTF8.GetBytes(key);
        if (bytes.Length < MinKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt__SigningKey is {bytes.Length} bytes; use at least {MinKeyBytes} random characters (HS256 needs 256 bits).");
        }
        return new JwtSettings(new SymmetricSecurityKey(bytes));
    }

    /// <summary>The checks every incoming token must pass (used by the JWT bearer handler).</summary>
    public TokenValidationParameters ValidationParameters() => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = SigningKey,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = ClockSkew,
        NameClaimType = NameClaim,
        RoleClaimType = RoleClaim,
    };
}
