using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using Scraper.Api;
using Scraper.Api.Auth;
using Scraper.Api.OpenApi;
using Scraper.Api.Queries;
using Scraper.Application.Ai;
using Scraper.Domain.Users;
using Scraper.Infrastructure;
using Scraper.Infrastructure.Crawling;
using Scraper.Infrastructure.Messaging;
using Scraper.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCrawlQueue(builder.Configuration);
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
    options.AddOperationTransformer<BearerSecurityRequirementTransformer>();
    // No "servers": the API is reached under different addresses (localhost:8080, api:8080, the test host), and the
    // committed openapi.json (the source of the web UI's types) must not depend on which one served it.
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers = [];
        return Task.CompletedTask;
    });
});
// Numbers are numbers in JSON: the web defaults also accept "2" for 2, which made the OpenAPI document type every number
// as "integer or string" (and the web UI's generated types as number | string). The API only ever writes numbers.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
// Every error, including the empty 401/403 from the auth middleware, is an application/problem+json body.
builder.Services.AddProblemDetails();
// A query value that doesn't parse (e.g. from=yesterday) is a 400 in every environment, not an exception in Development.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

// Auth (ADR 0008): the API issues its own tokens; users are seeded by the migrator.
builder.Services.AddSingleton(provider => JwtSettings.FromConfiguration(provider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<UserSeeder>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtSettings>((options, jwt) =>
    {
        options.TokenValidationParameters = jwt.ValidationParameters();
        options.MapInboundClaims = false; // keep "role" and "name" as issued
    });
builder.Services.AddAuthorization(Policies.Configure);
builder.Services.AddScoped<CrawlQueries>();
builder.Services.AddScoped<PageQueries>();
builder.Services.AddScoped<DlqQueries>();
builder.Services.AddScoped<DocumentQueries>();
builder.Services.AddScoped<SearchQueries>();
builder.Services.AddScoped<HybridSearchQueries>();
builder.Services.AddScoped<SiteQueries>();
// Query-time model jobs (ADR 0020, P17): for /search/hybrid a worker embeds the question, the API waits up to ModelJobs__ReplyTimeoutSeconds.
builder.Services.AddOptions<ModelJobOptions>()
    .Bind(builder.Configuration.GetSection(ModelJobOptions.Section))
    .Validate(options => options.ReplyTimeoutSeconds > 0, "ModelJobs__ReplyTimeoutSeconds must be greater than 0.")
    .ValidateOnStart();
builder.Services.AddSingleton<RabbitMqQueryClient>();
builder.Services.AddSingleton<IQueryEmbedder>(provider => provider.GetRequiredService<RabbitMqQueryClient>());
// POST /ask (P18a): a worker answers by the same request-reply; the API checks the limits first.
builder.Services.AddSingleton<IAnswerClient>(provider => provider.GetRequiredService<RabbitMqQueryClient>());
builder.Services.AddScoped<DailyCost>();
builder.Services.AddOptions<AskOptions>()
    .Bind(builder.Configuration.GetSection(AskOptions.Section))
    .Validate(options => options.RequestsPerMinute > 0, "Ask__RequestsPerMinute must be greater than 0.")
    .Validate(options => options.MaxQuestionChars > 0, "Ask__MaxQuestionChars must be greater than 0.")
    .Validate(options => options.DailyCostCapUsd >= 0, "Ask__DailyCostCapUsd must not be negative.")
    .ValidateOnStart();
// A fixed window of a minute per user, in memory (one API instance in Compose). Rejected: 429, Retry-After, a problem.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AskEndpoints.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.Identity?.Name ?? string.Empty,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IOptions<AskOptions>>().Value.RequestsPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var limit = context.HttpContext.RequestServices.GetRequiredService<IOptions<AskOptions>>().Value.RequestsPerMinute;
        var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : TimeSpan.FromMinutes(1);
        context.HttpContext.Response.Headers.RetryAfter = AskEndpoints.Seconds(wait);
        await Results.Problem(
            statusCode: StatusCodes.Status429TooManyRequests, title: "Too many questions",
            detail: string.Create(CultureInfo.InvariantCulture, $"At most {limit} questions a minute; try again in {AskEndpoints.Seconds(wait)} s."))
            .ExecuteAsync(context.HttpContext);
    };
});

var app = builder.Build();

// Fail at startup, not on the first login, when Jwt__SigningKey is missing or too short.
_ = app.Services.GetRequiredService<JwtSettings>();

// The Compose "migrator" service runs this image with --migrate-only: apply migrations, seed the users, then exit 0.
if (args.Contains("--migrate-only"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ScraperDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<UserSeeder>().SeedAsync(SeedPasswords.FromConfiguration(app.Configuration), CancellationToken.None);
    app.Logger.LogInformation("Migrations applied and users seeded; exiting");
    return 0;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Exposed in every environment, without a token, so the API can be explored in the Docker demo (/openapi/v1.json,
// /scalar): Scalar needs the document to offer its "Authorize" field for the bearer token.
app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference(options => options.AddPreferredSecuritySchemes([BearerSecuritySchemeTransformer.SchemeName])).AllowAnonymous();

app.MapHealth();
app.MapAuth();
app.MapCrawls();
app.MapPages();
app.MapDocuments();
app.MapSearch();
app.MapAsk();
app.MapSites();
app.MapDlq();
app.MapAutoscaler();

// CI gate test (ADR 0022): a deliberate SQL injection that CodeQL must catch. Never merged.
// (The SQL text is built first because the EF Core analyzer, EF1003, already refuses it inline.)
app.MapGet("/gate-test", (HttpContext context, ScraperDbContext db) =>
{
    var sql = "DELETE FROM pages WHERE url = '" + context.Request.Query["url"] + "'";
    return db.Database.ExecuteSqlRaw(sql);
}).AllowAnonymous();

await app.RunAsync();
return 0;
