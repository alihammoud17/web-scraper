namespace Scraper.Application.Ai;

/// <summary>
/// Has a worker answer a question (P18a), by RabbitMQ request-reply (ADR 0020): the API never calls a model. Returns null
/// when no reply came within <c>ModelJobs__ReplyTimeoutSeconds</c>; a reply whose <see cref="AskReply.Error"/> is set means
/// the answer failed (the model, the database, or the job couldn't be sent).
/// </summary>
public interface IAnswerClient
{
    Task<AskReply?> AskAsync(string question, string? site, CancellationToken cancellationToken);
}
