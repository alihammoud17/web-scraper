using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RabbitMQ.Client;
using Scraper.Application.Ai;
using Scraper.Application.Crawling;
using Scraper.Application.Scaling;
using Scraper.Application.Search;
using Scraper.Infrastructure.Messaging;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Persistence.Stores;
using Scraper.Infrastructure.Scaling;
using StackExchange.Redis;

namespace Scraper.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers PostgreSQL (EF Core), the Redis multiplexer, the RabbitMQ connection factory and the reader of the
    /// autoscaler's status (Redis).
    /// Every value comes from configuration, which the hosts fill from environment variables.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings__Postgres is not set.");
        services.AddDbContext<ScraperDbContext>(options => options.UseNpgsql(postgres));
        services.AddScoped<ICrawlStore, PostgresCrawlStore>();
        services.AddSingleton<IModelCallLedger, PostgresModelCallLedger>();
        services.AddScoped<IEmbeddingStore, PostgresEmbeddingStore>();
        services.AddScoped<IChunkRetriever, PostgresChunkRetriever>(); // hybrid retrieval: /search/hybrid (API), /ask (worker)

        AddRedisAndRabbitMq(services, configuration);
        services.AddSingleton<IAutoscalerStatusReader>(provider => new RedisAutoscalerLog(provider.GetRequiredService<IConnectionMultiplexer>()));

        return services;
    }

    /// <summary>
    /// What the autoscaler (P14) needs, and nothing more: Redis (its status and decisions), the RabbitMQ connection and
    /// the work queue's length. No PostgreSQL, so the autoscaler needs no database settings.
    /// </summary>
    public static IServiceCollection AddAutoscalerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddRedisAndRabbitMq(services, configuration);
        services.TryAddSingleton(new RabbitMqTopology());
        services.TryAddSingleton<RabbitMqConnection>();
        services.TryAddSingleton<RabbitMqQueueStats>();
        services.AddSingleton<IWorkQueueStats>(provider => provider.GetRequiredService<RabbitMqQueueStats>());
        services.AddSingleton<IAutoscalerLog>(provider => new RedisAutoscalerLog(provider.GetRequiredService<IConnectionMultiplexer>()));
        return services;
    }

    private static void AddRedisAndRabbitMq(IServiceCollection services, IConfiguration configuration)
    {
        var redisOptions = ConfigurationOptions.Parse(configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings__Redis is not set."));
        // Keep retrying in the background instead of crashing at startup if Redis isn't up yet.
        redisOptions.AbortOnConnectFail = false;
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));

        services.AddSingleton<IConnectionFactory>(_ => new ConnectionFactory
        {
            HostName = Required(configuration, "RabbitMQ:Host"),
            UserName = Required(configuration, "RabbitMQ:Username"),
            Password = Required(configuration, "RabbitMQ:Password"),
        });
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] ?? throw new InvalidOperationException($"{key.Replace(":", "__", StringComparison.Ordinal)} is not set.");
}
