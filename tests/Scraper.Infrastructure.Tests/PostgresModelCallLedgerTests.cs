using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Domain.Ai;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Persistence.Stores;

namespace Scraper.Infrastructure.Tests;

/// <summary>The cost ledger (ADR 0020) and pgvector (ADR 0021) on a real PostgreSQL.</summary>
public class PostgresModelCallLedgerTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private PostgresModelCallLedger Ledger()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ScraperDbContext>(options => options.UseNpgsql(database.ConnectionString));
        return new PostgresModelCallLedger(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [PostgresFact]
    public async Task The_migrations_install_the_vector_extension()
    {
        await using var db = database.CreateContext();

        var installed = await db.Database.SqlQuery<string>($"SELECT extname AS \"Value\" FROM pg_extension WHERE extname = 'vector'").ToListAsync();

        Assert.Equal(["vector"], installed);
    }

    [PostgresFact]
    public async Task The_same_call_written_twice_is_one_row()
    {
        var call = ModelCall.Record(ModelCallKind.Chat, "claude-haiku-5-5", DateTimeOffset.UtcNow, TimeSpan.FromMilliseconds(420), 1_000, 100, 0.00015m, succeeded: true);
        var ledger = Ledger();

        await ledger.RecordAsync(call, CancellationToken.None);
        await ledger.RecordAsync(call, CancellationToken.None);

        await using var db = database.CreateContext();
        var row = Assert.Single(await db.ModelCalls.Where(c => c.Id == call.Id).ToListAsync());
        Assert.Equal(ModelCallKind.Chat, row.Kind);
        Assert.Equal(0.00015m, row.CostUsd);
        Assert.Equal(420, row.DurationMs);
    }

    [PostgresFact]
    public async Task An_unknown_cost_and_missing_tokens_are_stored_as_null()
    {
        var call = ModelCall.Record(ModelCallKind.Embed, "some-new-model", DateTimeOffset.UtcNow, TimeSpan.Zero, null, null, null, succeeded: false);

        await Ledger().RecordAsync(call, CancellationToken.None);

        await using var db = database.CreateContext();
        var row = await db.ModelCalls.SingleAsync(c => c.Id == call.Id);
        Assert.Null(row.CostUsd);
        Assert.Null(row.InputTokens);
        Assert.False(row.Succeeded);
    }
}
