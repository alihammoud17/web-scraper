using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Ai;
using Scraper.Contracts;
using Scraper.Domain.Ai;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// <c>POST /ask</c> with a fake worker (<see cref="FakeAnswerClient"/>). Validation and the rate limit are decided before
/// the database is read; the answers and the cost cap read <c>model_calls</c>, so they need Postgres. xUnit makes a new
/// instance per test, so each test has its own database (the cost cap sums the whole table).
/// </summary>
public sealed class AskTests : IAsyncLifetime
{
    private readonly PostgresDatabase _database = new();

    private static readonly AskAnswer Grounded = new(
        AskStatus.Grounded,
        "Wrap the steps in withCredentials [1].",
        [new AskCitationData(1, Guid.CreateVersion7(), Guid.CreateVersion7(), "jenkins-io", "https://www.jenkins.io/doc/book/pipeline/jenkinsfile/",
            "Using a Jenkinsfile", ["Handling credentials"], "Use <mark>withCredentials</mark>", "CC BY-SA 4.0")],
        "claude-haiku-5-5",
        "Every sentence cites one of the 6 excerpts sent ([1]).");

    [Fact]
    public async Task A_blank_or_too_long_question_is_a_validation_problem_and_publishes_nothing()
    {
        await using var factory = new ApiFactory();
        var client = factory.ClientAs(UserRole.Viewer);

        var blank = await client.PostAsJsonAsync("/ask", new AskRequest("   "));
        var tooLong = await client.PostAsJsonAsync("/ask", new AskRequest(new string('a', 501)));

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Contains("Required", await blank.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Contains("At most 500 characters", await tooLong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(factory.Answers.Questions);
    }

    [Fact]
    public async Task The_sixth_question_in_a_minute_gets_429_with_Retry_After_and_other_users_are_not_held_up()
    {
        await using var factory = new ApiFactory();
        var viewer = factory.ClientAs(UserRole.Viewer);
        for (var i = 0; i < 5; i++)
        {
            // Blank questions: each one counts, and none needs a database.
            Assert.Equal(HttpStatusCode.BadRequest, (await viewer.PostAsJsonAsync("/ask", new AskRequest(""))).StatusCode);
        }

        var sixth = await viewer.PostAsJsonAsync("/ask", new AskRequest(""));
        var admin = await factory.ClientAs(UserRole.Admin).PostAsJsonAsync("/ask", new AskRequest(""));

        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Equal("application/problem+json", sixth.Content.Headers.ContentType?.MediaType);
        Assert.InRange(sixth.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, 60);
        Assert.Contains("At most 5 questions a minute", await sixth.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, admin.StatusCode);
    }

    [PostgresFact]
    public async Task A_worker_answer_is_returned_with_its_status_citations_and_model()
    {
        await using var factory = new ApiFactory(_database.ConnectionString);
        factory.Answers.Reply = new AskReply(Grounded, null);

        var response = await factory.ClientAs(UserRole.Viewer).PostAsJsonAsync("/ask", new AskRequest("  How do I use withCredentials?  ", " jenkins-io "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AskResponse>();
        Assert.NotNull(body);
        Assert.Equal("grounded", body.Status);
        Assert.Equal("Wrap the steps in withCredentials [1].", body.Answer);
        Assert.Equal("claude-haiku-5-5", body.Model);
        var citation = Assert.Single(body.Citations);
        Assert.Equal((1, "https://www.jenkins.io/doc/book/pipeline/jenkinsfile/", "CC BY-SA 4.0"), (citation.Number, citation.Url, citation.Licence));
        Assert.Equal(("How do I use withCredentials?", "jenkins-io"), Assert.Single(factory.Answers.Questions));
    }

    [PostgresFact]
    public async Task No_reply_in_time_is_504_and_an_error_reply_is_502_without_the_worker_error()
    {
        await using var factory = new ApiFactory(_database.ConnectionString);
        var client = factory.ClientAs(UserRole.Viewer);

        factory.Answers.Reply = null;
        var timeout = await client.PostAsJsonAsync("/ask", new AskRequest("How do I archive artifacts?"));
        factory.Answers.Reply = new AskReply(null, "HttpRequestException: Connection refused (ollama:11434)");
        var failed = await client.PostAsJsonAsync("/ask", new AskRequest("How do I archive artifacts?"));

        Assert.Equal(HttpStatusCode.GatewayTimeout, timeout.StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        Assert.Equal("application/problem+json", failed.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("ollama", await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Once_today_s_model_calls_reach_the_cap_ask_answers_429_until_midnight_and_yesterday_does_not_count()
    {
        await using var factory = new ApiFactory(_database.ConnectionString);
        factory.Answers.Reply = new AskReply(Grounded, null);
        var client = factory.ClientAs(UserRole.Viewer);
        var now = DateTimeOffset.UtcNow;
        await RecordAsync(factory, now.AddDays(-1), 5.00m);
        await RecordAsync(factory, now, 0.60m);
        await RecordAsync(factory, now, null); // unknown price (Ollama): counts as 0

        var below = await client.PostAsJsonAsync("/ask", new AskRequest("How do I archive artifacts?"));
        await RecordAsync(factory, now, 0.40m);
        var spent = await client.PostAsJsonAsync("/ask", new AskRequest("How do I archive artifacts?"));

        Assert.Equal(HttpStatusCode.OK, below.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, spent.StatusCode);
        Assert.Contains("Daily model budget of $1.00 is spent; /ask reopens at 00:00 UTC.", await spent.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var untilMidnight = now.UtcDateTime.Date.AddDays(1) - now.UtcDateTime;
        Assert.InRange(spent.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, untilMidnight.TotalSeconds - 60, untilMidnight.TotalSeconds + 1);
        Assert.Single(factory.Answers.Questions); // the refused question was never published
    }

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync();

    private static async Task RecordAsync(ApiFactory factory, DateTimeOffset calledAt, decimal? cost)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScraperDbContext>();
        db.ModelCalls.Add(ModelCall.Record(ModelCallKind.Chat, "claude-haiku-5-5", calledAt, TimeSpan.FromSeconds(2), 4_600, 200, cost, succeeded: true));
        await db.SaveChangesAsync();
    }
}
