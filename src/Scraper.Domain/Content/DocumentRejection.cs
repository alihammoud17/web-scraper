using Scraper.Domain.Urls;

namespace Scraper.Domain.Content;

/// <summary>
/// A page whose extracted candidate failed validation (or whose extractor failed): only the reasons are kept, so they can
/// be counted. A jump in rejections is how a broken selector shows up. One row per crawl task, so a redelivered message
/// doesn't record the same rejection twice.
/// </summary>
public sealed class DocumentRejection
{
    private DocumentRejection()
    {
    }

    public Guid Id { get; private set; }

    public Guid CrawlTaskId { get; private set; }

    public Guid PageId { get; private set; }

    public string SiteId { get; private set; } = null!;

    public NormalizedUrl Url { get; private set; } = null!;

    /// <summary>Why the candidate was rejected, e.g. "missing manufacturer" or "extractor error: …".</summary>
    public IReadOnlyList<string> Reasons { get; private set; } = [];

    /// <summary>The candidate's title, when the extractor got that far; helps find the page.</summary>
    public string? Title { get; private set; }

    public DateTimeOffset RejectedAt { get; private set; }

    public static DocumentRejection Record(
        Guid crawlTaskId, Guid pageId, string siteId, NormalizedUrl url, IEnumerable<string> reasons, string? title, DateTimeOffset rejectedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(reasons);
        string[] list = [.. reasons];
        if (list.Length == 0 || list.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A rejection needs at least one non-blank reason.", nameof(reasons));
        }
        return new DocumentRejection
        {
            Id = Guid.CreateVersion7(),
            CrawlTaskId = crawlTaskId,
            PageId = pageId,
            SiteId = siteId,
            Url = url,
            Reasons = list,
            Title = string.IsNullOrWhiteSpace(title) ? null : title,
            RejectedAt = rejectedAt,
        };
    }
}
