using System.Diagnostics;
using Scraper.Domain.Sites;
using Scraper.Infrastructure.Crawling;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Tests;

public sealed class RedisRateLimiterTests : IDisposable
{
    private readonly string _authority = $"rate-test-{Guid.NewGuid():N}.example";
    private readonly List<ConnectionMultiplexer> _connections = [];

    [RedisFact]
    public async Task Eight_workers_together_stay_within_the_site_rate()
    {
        // 8 limiters with their own connections act like 8 worker containers sharing one site budget.
        var limit = new RateLimit(5m);
        var duration = TimeSpan.FromSeconds(3);
        var clock = Stopwatch.StartNew();
        var grants = new List<TimeSpan>();

        var workers = Enumerable.Range(0, 8).Select(async _ =>
        {
            var limiter = new RedisRateLimiter(Connect());
            using var stop = new CancellationTokenSource(duration);
            try
            {
                while (true)
                {
                    await limiter.AcquireAsync(_authority, limit, stop.Token);
                    lock (grants)
                    {
                        grants.Add(clock.Elapsed);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Time's up for this worker.
            }
        });
        await Task.WhenAll(workers);

        // A full bucket (1 token) plus 3 s × 5 tokens/s = at most 16 grants.
        Assert.InRange(grants.Count, 12, 16);

        // Redis grants tokens at least 200 ms apart, but the test only sees a grant when the awaiting task resumes,
        // which a busy CI runner can delay by tens of milliseconds, so two observed grants can look closer than they
        // were (a 183 ms "gap" failed a 190 ms check once). So check the bucket's real guarantee instead: any 1 s window
        // holds at most capacity + rate × 1 s = 6 grants. That stays true unless an observation is delayed by more than
        // 200 ms, and a burst (several workers granted at once) still breaks it.
        var times = grants.Order().ToList();
        var busiest = times.Max(start => times.Count(t => t >= start && t < start + TimeSpan.FromSeconds(1)));
        Assert.True(busiest <= 6, $"{busiest} grants within one second; the bucket allows at most 6.");
    }

    [RedisFact]
    public async Task Different_sites_have_separate_budgets()
    {
        var limiter = new RedisRateLimiter(Connect());
        var limit = new RateLimit(0.2m); // one request per 5 s
        var otherAuthority = _authority + ".other";
        var clock = Stopwatch.StartNew();

        await limiter.AcquireAsync(_authority, limit, CancellationToken.None);
        await limiter.AcquireAsync(otherAuthority, limit, CancellationToken.None);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), "The second site waited for the first site's budget.");
        await _connections[0].GetDatabase().KeyDeleteAsync(RedisRateLimiter.Key(otherAuthority));
    }

    [RedisFact]
    public async Task Test_site_profiles_have_separate_buckets()
    {
        // The real authorities of the two TestSite profiles (same container, different host names). Their bucket keys
        // are reset before and deleted after the test, so run it against a Redis with no crawl in progress.
        const string testsite = "testsite:8080", bench = "testsite-bench:8080";
        var limiter = new RedisRateLimiter(Connect());
        var database = _connections[0].GetDatabase();
        await database.KeyDeleteAsync([RedisRateLimiter.Key(testsite), RedisRateLimiter.Key(bench)]);
        try
        {
            await limiter.AcquireAsync(testsite, new RateLimit(5m), CancellationToken.None); // testsite's bucket is now empty
            var testsiteBucket = await database.HashGetAllAsync(RedisRateLimiter.Key(testsite));

            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 20; i++)
            {
                await limiter.AcquireAsync(bench, new RateLimit(200m), CancellationToken.None);
            }
            var benchElapsed = clock.Elapsed;

            // Separation, checked on the bucket state itself (no timing): 20 bench tokens left testsite's bucket untouched.
            Assert.True(await database.KeyExistsAsync(RedisRateLimiter.Key(bench)));
            Assert.Equal(
                testsiteBucket.OrderBy(e => e.Name.ToString()).Select(e => $"{e.Name}={e.Value}"),
                (await database.HashGetAllAsync(RedisRateLimiter.Key(testsite))).OrderBy(e => e.Name.ToString()).Select(e => $"{e.Name}={e.Value}"));

            // And bench really runs at its own rate: about 95 ms of refills plus up to 25 ms of jitter per wait. At testsite's
            // 5 req/s the same 20 tokens would take 3.8 s, so the bound is loose enough for a busy CI runner.
            Assert.True(benchElapsed < TimeSpan.FromSeconds(2), $"20 bench tokens took {benchElapsed.TotalMilliseconds:F0} ms.");
        }
        finally
        {
            await database.KeyDeleteAsync([RedisRateLimiter.Key(testsite), RedisRateLimiter.Key(bench)]);
        }
    }

    public void Dispose()
    {
        if (_connections.Count > 0)
        {
            _connections[0].GetDatabase().KeyDelete(RedisRateLimiter.Key(_authority));
        }
        _connections.ForEach(c => c.Dispose());
    }

    private ConnectionMultiplexer Connect()
    {
        var connection = TestRedis.Connect();
        lock (_connections)
        {
            _connections.Add(connection);
        }
        return connection;
    }
}
