namespace Scraper.Application.Ai;

/// <summary>
/// The body of a message on <c>query.tasks</c> (P17, ADR 0020): embed one search question for the API, which waits for the
/// reply until <see cref="Deadline"/>. <see cref="Id"/> is also the AMQP correlation id, and the natural key of the job's
/// dead-letter entry. A worker that takes the job after the deadline drops it: nobody waits for the answer any more.
/// </summary>
public sealed record QueryEmbeddingJob(Guid Id, string Text, DateTimeOffset Deadline);
