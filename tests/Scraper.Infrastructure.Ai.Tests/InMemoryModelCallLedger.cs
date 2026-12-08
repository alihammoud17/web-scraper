using Scraper.Application.Ai;
using Scraper.Domain.Ai;

namespace Scraper.Infrastructure.Ai.Tests;

internal sealed class InMemoryModelCallLedger : IModelCallLedger
{
    public List<ModelCall> Calls { get; } = [];

    public Task RecordAsync(ModelCall call, CancellationToken cancellationToken)
    {
        Calls.Add(call);
        return Task.CompletedTask;
    }
}
