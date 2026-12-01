using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Scraper.Api.Auth;
using Scraper.Domain.Users;

namespace Scraper.Api.Tests;

public class TokenServiceTests
{
    private static readonly JwtSettings Settings = JwtSettings.FromKey(ApiFactory.SigningKey);
    private static readonly User Admin = User.Create("admin", "hash", UserRole.Admin);

    [Fact]
    public async Task An_issued_token_validates_and_carries_the_user()
    {
        var now = DateTimeOffset.UtcNow;
        var response = new TokenService(Settings, new FixedTime(now)).Issue(Admin);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(response.AccessToken, Settings.ValidationParameters());

        Assert.True(result.IsValid, result.Exception?.Message);
        Assert.Equal("admin", result.ClaimsIdentity.Name);
        Assert.True(result.ClaimsIdentity.HasClaim("role", "admin"));
        Assert.Equal(Admin.Id.ToString(), result.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal("admin", response.Role);
        Assert.Equal(now + TimeSpan.FromMinutes(60), response.ExpiresAt);
    }

    [Fact]
    public void A_viewer_gets_the_viewer_role()
    {
        var response = new TokenService(Settings, TimeProvider.System).Issue(User.Create("viewer", "hash", UserRole.Viewer));
        Assert.Equal("viewer", response.Role);
        Assert.Equal("viewer", new JsonWebToken(response.AccessToken).GetClaim("role").Value);
    }

    [Fact]
    public async Task A_token_expires_after_60_minutes()
    {
        // Issued 61 minutes ago: past its lifetime plus the 30 s clock skew.
        var response = new TokenService(Settings, new FixedTime(DateTimeOffset.UtcNow.AddMinutes(-61))).Issue(Admin);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(response.AccessToken, Settings.ValidationParameters());

        Assert.False(result.IsValid);
        Assert.IsType<SecurityTokenExpiredException>(result.Exception);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var other = JwtSettings.FromKey("another-signing-key-with-at-least-32-characters");
        var response = new TokenService(other, TimeProvider.System).Issue(Admin);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(response.AccessToken, Settings.ValidationParameters());

        Assert.False(result.IsValid);
        Assert.True(
            result.Exception is SecurityTokenInvalidSignatureException or SecurityTokenSignatureKeyNotFoundException,
            $"Expected a signature failure, got {result.Exception?.GetType().Name}.");
    }
}
