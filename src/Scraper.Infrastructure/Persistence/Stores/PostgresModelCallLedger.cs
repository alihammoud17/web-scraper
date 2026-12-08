using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Ai;
using Scraper.Domain.Ai;

namespace Scraper.Infrastructure.Persistence.Stores;

/// <summary>
/// <see cref="IModelCallLedger"/> on PostgreSQL. Each row is written by its own context (so its own transaction, never a
/// job's) with <c>ON CONFLICT (id) DO NOTHING</c>: writing the same call twice leaves one row (ADR 0010). A singleton, so
/// the singleton model clients can hold it.
/// </summary>
public sealed class PostgresModelCallLedger(IServiceScopeFactory scopes) : IModelCallLedger
{
    public async Task RecordAsync(ModelCall call, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScraperDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO model_calls (id, called_at, kind, model, input_tokens, output_tokens, cost_usd, duration_ms, cache_hit, succeeded)
            VALUES ({call.Id}, {call.CalledAt}, {call.Kind.ToString()}, {call.Model}, {call.InputTokens}, {call.OutputTokens},
                    {call.CostUsd}, {call.DurationMs}, {call.CacheHit}, {call.Succeeded})
            ON CONFLICT (id) DO NOTHING
            """, cancellationToken);
    }
}
