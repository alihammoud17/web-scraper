using System.Globalization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Scraper.Contracts;
using Scraper.Domain.Users;

namespace Scraper.Api.Auth;

/// <summary>Issues the API's own JWTs: subject, username and role, valid for <see cref="JwtSettings.Lifetime"/>.</summary>
public sealed class TokenService(JwtSettings settings, TimeProvider time)
{
    private readonly JsonWebTokenHandler _handler = new();

    public TokenResponse Issue(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = time.GetUtcNow();
        var expiresAt = now + JwtSettings.Lifetime;
        var role = Roles.Of(user.Role);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = JwtSettings.Issuer,
            Audience = JwtSettings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString("D", CultureInfo.InvariantCulture),
                [JwtSettings.NameClaim] = user.Username,
                [JwtSettings.RoleClaim] = role,
            },
        });
        return new TokenResponse(token, "Bearer", expiresAt, role);
    }
}
