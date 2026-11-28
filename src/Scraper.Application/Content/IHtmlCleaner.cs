using Scraper.Domain.Content;

namespace Scraper.Application.Content;

/// <summary>
/// Turns HTML into ordered, structured blocks (headings, paragraphs, lists, code, tables), after removing what isn't
/// content: scripts, styles, navigation, footers, ads, cookie banners, comment sections and images. A pure function: the
/// same HTML always gives the same blocks, which keeps content hashes stable.
/// </summary>
public interface IHtmlCleaner
{
    /// <param name="html">The page or fragment.</param>
    /// <param name="rootSelector">CSS selector of the content root; the whole body when null. No match gives no blocks.</param>
    IReadOnlyList<Block> ToBlocks(string html, string? rootSelector = null);
}
