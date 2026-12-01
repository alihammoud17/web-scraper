namespace Scraper.Api;

/// <summary>A requested page: <c>page</c> from 1 (default 1), <c>pageSize</c> 1–100 (default 20).</summary>
public readonly record struct PageRequest(int Page, int PageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public int Offset => (Page - 1) * PageSize;

    /// <summary>Reads the query values; an out-of-range value adds a validation error and falls back to the default.</summary>
    public static PageRequest From(int? page, int? pageSize, Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (page is < 1)
        {
            errors["page"] = ["Must be 1 or more."];
        }
        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Must be between 1 and {MaxPageSize}."];
        }
        return new PageRequest(page is >= 1 ? page.Value : 1, pageSize is >= 1 and <= MaxPageSize ? pageSize.Value : DefaultPageSize);
    }
}
