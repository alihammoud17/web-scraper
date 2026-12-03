using Scraper.Application.Scaling;
using Scraper.Autoscaler;
using Scraper.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

// One line per entry with a timestamp, so every scaling decision is a single line in "docker compose logs autoscaler".
builder.Logging.AddSimpleConsole(console =>
{
    console.SingleLine = true;
    console.TimestampFormat = "HH:mm:ss ";
    console.UseUtcTimestamp = true;
});

// Autoscaler__* settings (compose maps AUTOSCALER_* from .env); missing ones keep the defaults (min 2, max 4, 20, 30 s, 60 s).
var config = builder.Configuration.GetSection("Autoscaler");
var defaults = AutoscalerOptions.Default;
var options = new AutoscalerOptions(
    config.GetValue("MinWorkers", defaults.MinWorkers),
    config.GetValue("MaxWorkers", defaults.MaxWorkers),
    config.GetValue("MessagesPerWorker", defaults.MessagesPerWorker),
    config.GetValue("CooldownSeconds", (int)defaults.Cooldown.TotalSeconds),
    config.GetValue("ScaleInDelaySeconds", (int)defaults.ScaleInDelay.TotalSeconds));

// docker-compose.yml mounts the repository read-only at /project, so compose reads the same compose file and .env as the
// host. A fixed path, not a setting: it is part of the compose file, not something to configure.
const string projectDirectory = "/project";
var runner = new ProcessRunner();
var projectName = await ComposeScaler.DetectProjectNameAsync(runner, Environment.MachineName, CancellationToken.None);

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddAutoscalerInfrastructure(builder.Configuration);
builder.Services.AddSingleton<IProcessRunner>(runner);
builder.Services.AddSingleton<IWorkerScaler>(new ComposeScaler(runner, projectDirectory, projectName));
builder.Services.AddHostedService<AutoscalerService>();

await builder.Build().RunAsync();
