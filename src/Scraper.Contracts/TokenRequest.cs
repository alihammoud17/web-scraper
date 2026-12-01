namespace Scraper.Contracts;

/// <summary>Body of <c>POST /auth/token</c>: the seeded users are <c>admin</c> and <c>viewer</c>.</summary>
public sealed record TokenRequest(string Username, string Password);
