using Scraper.Api.Auth;

namespace Scraper.Api.Tests;

public class JwtSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_key_is_refused(string? key)
    {
        var error = Assert.Throws<InvalidOperationException>(() => JwtSettings.FromKey(key));
        Assert.Equal("Jwt__SigningKey is not set.", error.Message);
    }

    [Fact]
    public void A_key_under_32_bytes_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => JwtSettings.FromKey(new string('k', 31)));
        Assert.Contains("31 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_32_byte_key_is_accepted()
    {
        var settings = JwtSettings.FromKey(new string('k', 32));
        Assert.Equal(32, settings.SigningKey.Key.Length);
    }

    [Fact]
    public void The_host_does_not_start_with_a_short_key()
    {
        using var factory = new ApiFactory(signingKey: "too-short");
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("Jwt__SigningKey", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_checks_issuer_audience_signature_and_lifetime()
    {
        var parameters = JwtSettings.FromKey(ApiFactory.SigningKey).ValidationParameters();
        Assert.True(parameters.ValidateIssuer);
        Assert.True(parameters.ValidateAudience);
        Assert.True(parameters.ValidateIssuerSigningKey);
        Assert.True(parameters.ValidateLifetime);
        Assert.Equal(TimeSpan.FromSeconds(30), parameters.ClockSkew);
        Assert.Equal("role", parameters.RoleClaimType);
    }
}
