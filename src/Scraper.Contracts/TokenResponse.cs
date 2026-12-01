namespace Scraper.Contracts;

/// <summary>
/// Body of a 200 from <c>POST /auth/token</c>. Send the token as <c>Authorization: Bearer &lt;AccessToken&gt;</c> until
/// <see cref="ExpiresAt"/>; <see cref="Role"/> is "admin" or "viewer".
/// </summary>
public sealed record TokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, string Role);
