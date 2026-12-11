namespace Scraper.Domain.Crawling;

/// <summary>
/// Which queue a dead letter came from: a crawl task (<c>crawl.dead</c>), an index job (<c>index.dead</c>, P16b) or a
/// query job (<c>query.dead</c>, P17).
/// </summary>
public enum DeadLetterKind
{
    Crawl,
    Index,
    Query,
}
