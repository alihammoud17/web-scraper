namespace Scraper.Contracts;

/// <summary>
/// Body of <c>GET /pages/{id}/raw</c>: the page and its latest fetch. <see cref="RawHtml"/> is the HTML as received (the
/// rendered DOM for browser sites), returned as a JSON string so it never runs as a page on the API's origin; it is null
/// when nothing was stored (a 304, a redirect, a non-HTML body). Header names are lowercase.
/// </summary>
public sealed record PageRawResponse(
    Guid PageId,
    string SiteId,
    string Url,
    DateTimeOffset? RemovedAt,
    Guid FetchId,
    DateTimeOffset FetchedAt,
    string FetchMode,
    int StatusCode,
    IReadOnlyDictionary<string, string> Headers,
    string? ETag,
    DateTimeOffset? LastModified,
    string? RawHtml);
