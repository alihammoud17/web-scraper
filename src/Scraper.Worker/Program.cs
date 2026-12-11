using Microsoft.Extensions.Options;
using Scraper.Application.Ai;
using Scraper.Infrastructure;
using Scraper.Infrastructure.Ai;
using Scraper.Infrastructure.Browser;
using Scraper.Infrastructure.Crawling;
using Scraper.Infrastructure.Persistence;
using Scraper.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Below compose's stop_grace_period (30 s): time to finish and ack the in-flight task on SIGTERM.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(25));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCrawler(builder.Configuration);
builder.Services.AddBrowserFetching(builder.Configuration); // only Browser sites use it; Chromium starts on first use
builder.Services.AddModels(builder.Configuration); // chat + embedding clients, every call in model_calls (ADR 0020)
builder.Services.AddScoped<IndexVersion>(); // index jobs: embed a new version's chunks (P16b)
builder.Services.AddScoped<EmbedQuery>(); // query jobs: embed a search question for the API (P17)
builder.Services.AddOptions<AskOptions>().Bind(builder.Configuration.GetSection(AskOptions.Section))
    .Validate(options => options.MaxOutputTokens > 0, "Ask__MaxOutputTokens must be greater than 0.").ValidateOnStart();
builder.Services.AddSingleton(provider => provider.GetRequiredService<IOptions<AskOptions>>().Value);
builder.Services.AddScoped<AnswerQuestion>(); // ask jobs: answer a question with cited excerpts (P18a)
builder.Services.AddScoped<ChunkBackfill>();
builder.Services.AddScoped<IndexBackfill>();

// `docker compose run --rm worker --reindex`: chunk the current versions without chunks, enqueue an index job for every
// current version with an unembedded chunk, then exit (P16b). The running workers' index consumers do the embedding.
if (args.Contains("--reindex"))
{
    using var host = builder.Build();
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<IndexBackfill>().RunAsync(CancellationToken.None);
    return 0;
}

builder.Services.AddHostedService<HeartbeatService>();
builder.Services.AddHostedService<CrawlTaskConsumerService>();
builder.Services.AddHostedService<IndexJobConsumerService>();
builder.Services.AddHostedService<QueryJobConsumerService>();
builder.Services.AddHostedService<DeadLetterRecorderService>();
builder.Services.AddHostedService<FetchProbeService>();

await builder.Build().RunAsync();
return 0;
