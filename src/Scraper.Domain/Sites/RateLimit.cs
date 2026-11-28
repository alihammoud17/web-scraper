namespace Scraper.Domain.Sites;

/// <summary>Maximum request rate for one site, shared by all workers (enforced in Redis, ADR 0004).</summary>
public sealed record RateLimit
{
    /// <summary>
    /// Hard ceiling against absurd values. It's high enough for the local benchmark site (<c>testsite-bench</c>,
    /// 200 req/s); that the real sites stay polite (at most 1 req/s) is checked by a model test on the seeded sites.
    /// </summary>
    public const decimal MaxRequestsPerSecond = 200m;

    public RateLimit(decimal requestsPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(requestsPerSecond, 0m);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(requestsPerSecond, MaxRequestsPerSecond);
        RequestsPerSecond = requestsPerSecond;
    }

    public decimal RequestsPerSecond { get; }
}
