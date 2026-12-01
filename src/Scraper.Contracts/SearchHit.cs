namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /search</c>, best match first. <see cref="Snippet"/> is safe HTML: the document's text is
/// HTML-encoded and only the matched words are wrapped in <c>&lt;mark&gt;</c>, so it can be shown as is.
/// <see cref="Rank"/> is PostgreSQL's <c>ts_rank</c> (only useful for ordering).
/// </summary>
public sealed record SearchHit(Guid DocumentId, string SiteId, string Url, string Title, string Kind, double Rank, string Snippet, DateTimeOffset ChangedAt);
