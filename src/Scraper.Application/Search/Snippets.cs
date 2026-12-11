using System.Net;

namespace Scraper.Application.Search;

/// <summary>
/// Turns a <c>ts_headline</c> fragment into safe HTML. PostgreSQL marks the matches with two control characters that
/// cleaned text never contains (<see cref="Start"/>, <see cref="Stop"/>); the fragment is HTML-encoded first, so scraped
/// markup (a <c>&lt;script&gt;</c> in a forum post) stays text, and only then do the markers become <c>&lt;mark&gt;</c>.
/// </summary>
public static class Snippets
{
    public const char Start = '\u0002';
    public const char Stop = '\u0003';

    /// <summary>The <c>ts_headline</c> options: up to two fragments of 10–30 words, joined with an ellipsis.</summary>
    public static readonly string HeadlineOptions =
        $"StartSel={Start}, StopSel={Stop}, MaxFragments=2, MaxWords=30, MinWords=10, FragmentDelimiter=\" … \"";

    public static string ToHtml(string headline)
    {
        ArgumentNullException.ThrowIfNull(headline);
        return WebUtility.HtmlEncode(headline)
            .Replace(Start.ToString(), "<mark>", StringComparison.Ordinal)
            .Replace(Stop.ToString(), "</mark>", StringComparison.Ordinal);
    }
}
