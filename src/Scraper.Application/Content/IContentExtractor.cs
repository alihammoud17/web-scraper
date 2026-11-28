using Scraper.Domain.Urls;

namespace Scraper.Application.Content;

/// <summary>
/// One site's rules for turning a fetched page into a document candidate: CSS selectors and parsing rules, no AI. Pure
/// (no I/O): it only reads the HTML it is given. Listing and tool pages are <see cref="ExtractionResult.NotADocument"/>.
/// </summary>
public interface IContentExtractor
{
    /// <summary>The site this extractor handles (<c>SiteConfig.Id</c>).</summary>
    string SiteId { get; }

    ExtractionResult Extract(string html, NormalizedUrl url);
}
