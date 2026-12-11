namespace Scraper.Application.Ai;

/// <summary>
/// Embeds a search question on a worker, by RabbitMQ request-reply (ADR 0020): the API never calls a model. Returns null
/// when no usable reply came within <c>ModelJobs__ReplyTimeoutSeconds</c> (no worker, the model failed, the broker is
/// down); the caller then answers without the vector.
/// </summary>
public interface IQueryEmbedder
{
    Task<QueryEmbedding?> EmbedAsync(string text, CancellationToken cancellationToken);
}
