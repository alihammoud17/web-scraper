using Scraper.Application.Ai;
using Scraper.Infrastructure;
using Scraper.Infrastructure.Ai;
using Scraper.Infrastructure.Browser;
using Scraper.Infrastructure.Crawling;
using Scraper.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Below compose's stop_grace_period (30 s): time to finish and ack the in-flight task on SIGTERM.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(25));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCrawler(builder.Configuration);
builder.Services.AddBrowserFetching(builder.Configuration); // only Browser sites use it; Chromium starts on first use
builder.Services.AddModels(builder.Configuration); // chat + embedding clients, every call in model_calls (ADR 0020)
builder.Services.AddScoped<IndexVersion>(); // index jobs: embed a new version's chunks (P16b)

builder.Services.AddHostedService<HeartbeatService>();
builder.Services.AddHostedService<CrawlTaskConsumerService>();
builder.Services.AddHostedService<IndexJobConsumerService>();
builder.Services.AddHostedService<DeadLetterRecorderService>();
builder.Services.AddHostedService<FetchProbeService>();

await builder.Build().RunAsync();
