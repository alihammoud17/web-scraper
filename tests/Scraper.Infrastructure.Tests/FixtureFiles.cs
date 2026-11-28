using System.Net;
using System.Text.RegularExpressions;

namespace Scraper.Infrastructure.Tests;

/// <summary>Raw HTTP responses captured once from the live sites (Fixtures/README.md).</summary>
internal static partial class FixtureFiles
{
    public static string Read(string site, string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", site, file));

    /// <summary>
    /// The static check: <paramref name="value"/> appears in the raw response's markup, with scripts (and so any embedded
    /// JSON payload) removed, entities decoded and whitespace ignored. No browser and no JavaScript are involved.
    /// </summary>
    public static void AssertInRawMarkup(string rawHtml, string? value, string what)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }
        Assert.True(MarkupText(rawHtml).Contains(Squash(value), StringComparison.Ordinal), $"{what} '{value}' is not in the raw response.");
    }

    /// <summary>
    /// <paramref name="value"/> appears anywhere in the raw response, including data blocks such as JSON-LD (plain data
    /// in the response; nothing has to run to read it). Whitespace is ignored.
    /// </summary>
    public static void AssertInRawResponse(string rawHtml, string? value, string what)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }
        Assert.True(Squash(rawHtml).Contains(Squash(value), StringComparison.Ordinal), $"{what} '{value}' is not in the raw response.");
    }

    private static readonly Dictionary<string, string> Cache = [];

    private static string MarkupText(string rawHtml)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(rawHtml, out var text))
            {
                var withoutScripts = Scripts().Replace(rawHtml, " ");
                text = Squash(WebUtility.HtmlDecode(Tags().Replace(Comments().Replace(withoutScripts, ""), "")));
                Cache[rawHtml] = text;
            }
            return text;
        }
    }

    private static string Squash(string text) => Whitespace().Replace(WebUtility.HtmlDecode(text), "");

    [GeneratedRegex(@"<script\b.*?</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Scripts();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
