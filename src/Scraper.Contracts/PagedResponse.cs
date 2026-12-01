namespace Scraper.Contracts;

/// <summary>One page of a list: <see cref="Total"/> counts every match, so a client can show page numbers.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
