namespace Scraper.Application.Ai;

/// <summary>
/// The body of an ask job on <c>query.tasks</c> (P18a), told apart from an embed job by the AMQP <c>type</c>
/// <see cref="MessageType"/>. It has the same <see cref="Id"/>, <see cref="Text"/> and <see cref="Deadline"/> as a
/// <see cref="QueryEmbeddingJob"/>, so a failed ask job is dead-lettered and listed in <c>/dlq</c> the same way.
/// <see cref="Site"/> limits retrieval to one site (null: every site).
/// </summary>
public sealed record AskJob(Guid Id, string Text, string? Site, DateTimeOffset Deadline)
{
    public const string MessageType = "ask";
}
