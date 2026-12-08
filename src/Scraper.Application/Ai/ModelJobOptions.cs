namespace Scraper.Application.Ai;

/// <summary>
/// Settings for query-time model jobs (ADR 0020), from <c>ModelJobs__*</c>: how long the API waits for a worker's reply
/// before <c>/ask</c> answers 504 and <c>/search/hybrid</c> falls back to keyword results. Used from P17.
/// </summary>
public sealed class ModelJobOptions
{
    public const string Section = "ModelJobs";

    public int ReplyTimeoutSeconds { get; set; } = 30;
}
