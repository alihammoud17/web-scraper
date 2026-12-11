using Microsoft.EntityFrameworkCore;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>
/// What the model calls of today (UTC) cost, summed from the <c>model_calls</c> ledger: <c>/ask</c>'s daily cost cap (P18a).
/// Calls of unknown price (null cost, e.g. local Ollama) count as 0.
/// </summary>
public sealed class DailyCost(ScraperDbContext db, TimeProvider time)
{
    public async Task<decimal> TodayAsync(CancellationToken cancellationToken)
    {
        var start = StartOfDay(time.GetUtcNow());
        return await db.ModelCalls.Where(c => c.CalledAt >= start).SumAsync(c => c.CostUsd, cancellationToken) ?? 0m;
    }

    /// <summary>00:00 UTC of the day <paramref name="now"/> falls in.</summary>
    public static DateTimeOffset StartOfDay(DateTimeOffset now) => new(now.UtcDateTime.Date, TimeSpan.Zero);
}
