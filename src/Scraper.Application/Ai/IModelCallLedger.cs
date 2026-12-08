using Scraper.Domain.Ai;

namespace Scraper.Application.Ai;

/// <summary>
/// Writes the cost ledger (<c>model_calls</c>, ADR 0020). Each row is its own short write, outside any job transaction,
/// so a call that was paid for stays recorded even when the job that made it rolls back.
/// </summary>
public interface IModelCallLedger
{
    Task RecordAsync(ModelCall call, CancellationToken cancellationToken);
}
