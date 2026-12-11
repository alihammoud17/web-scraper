using System.Globalization;
using Microsoft.Extensions.Options;
using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Application.Ai;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>
/// <c>POST /ask</c> (viewer, P18a): a cited answer, written on a worker by request-reply (ADR 0020). The API only checks the
/// question, the rate limit and the daily cost cap, publishes the job and waits.
/// </summary>
public static class AskEndpoints
{
    /// <summary>The per-user fixed window (<c>Ask__RequestsPerMinute</c>) set up in Program.cs.</summary>
    public const string RateLimitPolicy = "ask";

    public static IEndpointRouteBuilder MapAsk(this IEndpointRouteBuilder app)
    {
        app.MapPost("/ask", AskAsync)
            .RequireAuthorization(Policies.Viewer)
            .RequireRateLimiting(RateLimitPolicy)
            .WithTags("Ask")
            .WithName("Ask")
            .WithSummary("Answers a Jenkins or CI/CD question from the crawled documents, citing them as [n]. A worker retrieves "
                + "excerpts (hybrid search, licensed documents only) and asks the chat model; the server checks every citation. "
                + "Status: grounded, unverified or refused. 429 when the user's questions a minute or the daily model budget "
                + "are used up (Retry-After says when to try again), 504 when no worker answers in time, 502 when the answer failed.")
            .Produces<AskResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout);
        return app;
    }

    private static async Task<IResult> AskAsync(
        AskRequest request, IAnswerClient answers, DailyCost cost, IOptions<AskOptions> options, TimeProvider time,
        HttpContext http, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var question = request.Question?.Trim();
        if (string.IsNullOrEmpty(question))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["question"] = ["Required: a Jenkins or CI/CD question."] });
        }
        if (question.Length > limits.MaxQuestionChars)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["question"] = [$"At most {limits.MaxQuestionChars} characters."] });
        }
        if (await cost.TodayAsync(cancellationToken) >= limits.DailyCostCapUsd)
        {
            var now = time.GetUtcNow();
            http.Response.Headers.RetryAfter = Seconds(DailyCost.StartOfDay(now).AddDays(1) - now);
            return Results.Problem(
                statusCode: StatusCodes.Status429TooManyRequests, title: "Daily model budget spent",
                detail: string.Create(CultureInfo.InvariantCulture, $"Daily model budget of ${limits.DailyCostCapUsd:0.00##} is spent; /ask reopens at 00:00 UTC."));
        }

        var site = string.IsNullOrWhiteSpace(request.Site) ? null : request.Site.Trim();
        var reply = await answers.AskAsync(question, site, cancellationToken);
        if (reply is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status504GatewayTimeout, title: "No answer in time",
                detail: "No worker answered within the reply timeout (ModelJobs__ReplyTimeoutSeconds).");
        }
        if (reply.Answer is not { } answer)
        {
            // The worker's error (hosts, exception types) stays in the logs and /dlq, out of a viewer's response.
            return Results.Problem(
                statusCode: StatusCodes.Status502BadGateway, title: "The answer failed",
                detail: "The worker could not answer; the failed job is listed in /dlq.");
        }
        return Results.Ok(new AskResponse(
            answer.Status.ToString().ToLowerInvariant(),
            answer.Text,
            [.. answer.Citations.Select(c => new AskCitation(c.Number, c.DocumentId, c.SiteId, c.Url, c.Title, c.HeadingPath, c.Snippet, c.Licence))],
            answer.Model,
            answer.Reason));
    }

    /// <summary>A Retry-After value: whole seconds, rounded up, at least 1.</summary>
    public static string Seconds(TimeSpan wait) =>
        Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
}
