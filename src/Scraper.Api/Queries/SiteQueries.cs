using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>The configured sites, for <c>GET /sites</c> (a handful of rows, ordered by id).</summary>
public sealed class SiteQueries(ScraperDbContext db)
{
    public async Task<IReadOnlyList<SiteSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var sites = await db.Sites.AsNoTracking().OrderBy(s => s.Id).ToListAsync(cancellationToken);
        return [.. sites.Select(s => new SiteSummary(
            s.Id, s.Name, s.BaseUrl.Value, s.FetchMode.ToString(), s.RateLimit.RequestsPerSecond, s.MaxDepth, s.MaxPages))];
    }
}
