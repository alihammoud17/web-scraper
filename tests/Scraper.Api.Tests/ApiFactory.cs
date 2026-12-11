using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Api.Auth;
using Scraper.Application.Ai;
using Scraper.Application.Crawling;
using Scraper.Application.Scaling;
using Scraper.Domain.Urls;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// The real API host in memory. Settings come from <c>UseSetting</c>, never from the developer's environment. Without a
/// Postgres connection string the database setting points nowhere: fine for tests that never reach a handler that
/// queries it (auth failures, startup checks). RabbitMQ and Redis are never needed: the work queue, the seen set, the
/// page budget and the autoscaler's status are in-memory fakes, and <see cref="Queue"/> shows what was published.
/// </summary>
public sealed class ApiFactory(string? postgres = null, string signingKey = ApiFactory.SigningKey) : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-signing-key-with-at-least-32-characters!";
    public const string AdminPassword = "admin-test-password";
    public const string ViewerPassword = "viewer-test-password";

    public InMemoryQueue Queue { get; } = new();

    /// <summary>Index jobs a <c>/dlq</c> retry publishes instead of sending them to RabbitMQ.</summary>
    public InMemoryIndexQueue IndexQueue { get; } = new();

    /// <summary>What a worker would reply to <c>/search/hybrid</c>'s query job (null: no reply in time, a degraded search).</summary>
    public FakeQueryEmbedder Embedder { get; } = new();

    /// <summary>What a worker would reply to <c>POST /ask</c>'s ask job (null: no reply in time).</summary>
    public FakeAnswerClient Answers { get; } = new();

    /// <summary>What <c>GET /autoscaler</c> reads instead of Redis.</summary>
    public FakeAutoscalerStatus Autoscaler { get; } = new();

    /// <summary>A client that sends a valid token for the role, or none for <c>null</c>.</summary>
    public HttpClient ClientAs(UserRole? role)
    {
        var client = CreateClient();
        if (role is { } r)
        {
            var token = new TokenService(JwtSettings.FromKey(SigningKey), TimeProvider.System)
                .Issue(User.Create(r == UserRole.Admin ? "admin" : "viewer", "hash", r)).AccessToken;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ITaskQueue>(Queue);
            services.AddSingleton<IIndexQueue>(IndexQueue);
            services.AddSingleton<ISeenUrlStore, NothingSeen>();
            services.AddSingleton<ICrawlBudget, UnlimitedBudget>();
            services.AddSingleton<IAutoscalerStatusReader>(Autoscaler);
            services.AddSingleton<IQueryEmbedder>(Embedder);
            services.AddSingleton<IAnswerClient>(Answers);
        });
        builder.UseSetting("ConnectionStrings:Postgres", postgres ?? "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1");
        builder.UseSetting("RabbitMQ:Host", "127.0.0.1");
        builder.UseSetting("RabbitMQ:Username", "none");
        builder.UseSetting("RabbitMQ:Password", "none");
        builder.UseSetting("Jwt:SigningKey", signingKey);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Seed:ViewerPassword", ViewerPassword);
    }
}

/// <summary>A clock stopped at a given instant, for tokens issued in the past.</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>A theory that needs a real PostgreSQL; skipped unless <c>SCRAPER_TEST_POSTGRES</c> is set.</summary>
public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(PostgresDatabase.AdminConnectionString))
        {
            Skip = $"Set {PostgresDatabase.Variable} to run Postgres-backed tests.";
        }
    }
}

/// <summary>Records published messages instead of sending them to RabbitMQ.</summary>
public sealed class InMemoryQueue : ITaskQueue
{
    public ConcurrentQueue<CrawlTaskMessage> Published { get; } = new();

    public Task PublishAsync(IReadOnlyList<CrawlTaskMessage> messages, CancellationToken cancellationToken)
    {
        foreach (var message in messages)
        {
            Published.Enqueue(message);
        }
        return Task.CompletedTask;
    }
}

/// <summary>Answers query jobs in place of RabbitMQ and a worker: <see cref="Reply"/>, or null (no reply in time).</summary>
public sealed class FakeQueryEmbedder : IQueryEmbedder
{
    public QueryEmbedding? Reply { get; set; }

    public ConcurrentQueue<string> Questions { get; } = new();

    public Task<QueryEmbedding?> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        Questions.Enqueue(text);
        return Task.FromResult(Reply);
    }
}

/// <summary>Answers ask jobs in place of RabbitMQ and a worker: <see cref="Reply"/>, or null (no reply in time).</summary>
public sealed class FakeAnswerClient : IAnswerClient
{
    public AskReply? Reply { get; set; }

    public ConcurrentQueue<(string Question, string? Site)> Questions { get; } = new();

    public Task<AskReply?> AskAsync(string question, string? site, CancellationToken cancellationToken)
    {
        Questions.Enqueue((question, site));
        return Task.FromResult(Reply);
    }
}

/// <summary>Records published index jobs instead of sending them to RabbitMQ.</summary>
public sealed class InMemoryIndexQueue : IIndexQueue
{
    public ConcurrentQueue<IndexJobMessage> Published { get; } = new();

    public Task PublishAsync(IReadOnlyList<IndexJobMessage> messages, CancellationToken cancellationToken)
    {
        foreach (var message in messages)
        {
            Published.Enqueue(message);
        }
        return Task.CompletedTask;
    }
}

/// <summary>The autoscaler's status as a test sets it: null means stopped.</summary>
public sealed class FakeAutoscalerStatus : IAutoscalerStatusReader
{
    public AutoscalerStatus? Status { get; set; }

    public List<ScalingEvent> Decisions { get; } = [];

    public Task<AutoscalerStatus?> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(Status);

    public Task<IReadOnlyList<ScalingEvent>> GetRecentDecisionsAsync(int count, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ScalingEvent>>([.. Decisions.Take(count)]);
}

internal sealed class NothingSeen : ISeenUrlStore
{
    public Task<bool> TryMarkSeenAsync(Guid crawlJobId, NormalizedUrl url, CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<IReadOnlyList<NormalizedUrl>> FilterUnseenAsync(Guid crawlJobId, IReadOnlyList<NormalizedUrl> urls, CancellationToken cancellationToken) =>
        Task.FromResult(urls);

    public Task MarkSeenAsync(Guid crawlJobId, IReadOnlyList<NormalizedUrl> urls, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class UnlimitedBudget : ICrawlBudget
{
    public Task<int> TryReserveAsync(Guid crawlJobId, int maxPages, int count, CancellationToken cancellationToken) => Task.FromResult(count);
}
