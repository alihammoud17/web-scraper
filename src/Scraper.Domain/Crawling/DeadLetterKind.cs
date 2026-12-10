namespace Scraper.Domain.Crawling;

/// <summary>Which queue a dead letter came from: a crawl task (<c>crawl.dead</c>) or an index job (<c>index.dead</c>, P16b).</summary>
public enum DeadLetterKind
{
    Crawl,
    Index,
}
