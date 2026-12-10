namespace Scraper.Application.Ai;

/// <summary>The index queue (embedding jobs, ADR 0020). Publishing returns only after the broker confirmed every message.</summary>
public interface IIndexQueue
{
    Task PublishAsync(IReadOnlyList<IndexJobMessage> messages, CancellationToken cancellationToken);
}
