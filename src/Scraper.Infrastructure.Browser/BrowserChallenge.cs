namespace Scraper.Infrastructure.Browser;

/// <summary>
/// Recognises bot-challenge pages (Cloudflare, hCaptcha, reCAPTCHA) by generic markers. Detection only: the crawler
/// never tries to solve, wait out or get around a challenge (docs/compliance/sites.md).
/// </summary>
public static class BrowserChallenge
{
    /// <summary>Elements that only challenge pages have.</summary>
    public const string ElementSelector =
        "#challenge-form, iframe[src*='challenges.cloudflare.com'], iframe[src*='hcaptcha.com'], iframe[src*='recaptcha']";

    private static readonly string[] ChallengeTitles = ["Just a moment", "Attention Required! | Cloudflare"];

    /// <summary>What gave the challenge away, or <c>null</c> for a normal page. Header names are lowercase.</summary>
    public static string? Detect(string title, IReadOnlyDictionary<string, string> headers, bool hasChallengeElement)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(headers);
        if (headers.TryGetValue("cf-mitigated", out var mitigated) && mitigated.Contains("challenge", StringComparison.OrdinalIgnoreCase))
        {
            return "cf-mitigated: challenge header";
        }
        if (ChallengeTitles.FirstOrDefault(t => title.StartsWith(t, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return $"title \"{known}\"";
        }
        return hasChallengeElement ? "challenge form or captcha frame" : null;
    }
}
