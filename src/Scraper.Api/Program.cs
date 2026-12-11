using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
app.MapSites();
app.MapDlq();
app.MapAutoscaler();

await app.RunAsync();
return 0;
