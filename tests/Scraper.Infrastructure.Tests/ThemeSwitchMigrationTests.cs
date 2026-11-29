using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Persistence.Migrations;

namespace Scraper.Infrastructure.Tests;

/// <summary>
/// The theme-switch migration purges the old sites' rows before deleting their seed rows, so a development database that
/// crawled them migrates by itself despite the RESTRICT foreign keys (ADR 0014). Real PostgreSQL, a throw-away database.
/// </summary>
public sealed class ThemeSwitchMigrationTests
{
    [PostgresFact]
    public async Task A_database_holding_rows_of_the_old_sites_migrates_and_keeps_other_rows()
    {
        var name = $"scraper_test_{Guid.NewGuid():N}";
        await AdminAsync($"CREATE DATABASE {name}");
        var connection = new NpgsqlConnectionStringBuilder(PostgresDatabase.AdminConnectionString) { Database = name }.ConnectionString;
        try
        {
            await using (var db = Context(connection))
            {
                var previous = db.Database.GetMigrations().Single(m => m.EndsWith("_AddThemeNeutralColumns", StringComparison.Ordinal));
                await db.GetService<IMigrator>().MigrateAsync(previous);
            }
            await ExecuteAsync(connection, OldSiteRows.Replace("{old}", OldSite, StringComparison.Ordinal)); // a crawl of an old site, plus a testsite page

            await using (var db = Context(connection))
            {
                await db.Database.MigrateAsync(); // must not fail on the RESTRICT keys

                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.False(await db.Sites.AnyAsync(s => SwitchThemeToJenkins.OldSiteIds.Contains(s.Id)));
                Assert.True(await db.Sites.AnyAsync(s => s.Id == "jenkins-io"));
                Assert.Equal(0, await db.CrawlJobs.CountAsync(j => j.SiteId == OldSite));
                Assert.Equal(0, await db.Documents.CountAsync());
                Assert.Equal(0, await db.ContentBlocks.CountAsync());
                Assert.Equal(0, await db.MetricsSnapshots.CountAsync());
                Assert.Equal(0, await db.DocumentRejections.CountAsync());
                Assert.Equal(0, await db.DeadLetterEntries.CountAsync());
                Assert.Equal(1, await db.Pages.CountAsync()); // the testsite page is untouched
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await AdminAsync($"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
        }
    }

    /// <summary>A site of the dropped theme; it still exists before the theme-switch migration.</summary>
    private static readonly string OldSite = SwitchThemeToJenkins.OldSiteIds[0];

    private const string OldSiteRows = """
        INSERT INTO crawl_jobs (id, site_id, mode, status, requested_at) VALUES
            ('00000000-0000-0000-0000-000000000001', '{old}', 'Full', 'Completed', now());
        INSERT INTO pages (id, site_id, url, first_seen_at) VALUES
            ('00000000-0000-0000-0000-000000000010', '{old}', 'https://old.example/item', now()),
            ('00000000-0000-0000-0000-000000000011', 'testsite', 'http://testsite:8080/keep', now());
        INSERT INTO crawl_tasks (id, crawl_job_id, url, depth, status, attempt_count, enqueued_at, page_id) VALUES
            ('00000000-0000-0000-0000-000000000020', '00000000-0000-0000-0000-000000000001', 'https://old.example/listing', 0, 'Succeeded', 1, now(), NULL);
        INSERT INTO crawl_tasks (id, crawl_job_id, url, depth, status, attempt_count, enqueued_at, page_id, discovered_by_task_id) VALUES
            ('00000000-0000-0000-0000-000000000021', '00000000-0000-0000-0000-000000000001', 'https://old.example/item', 1, 'Succeeded', 1, now(),
             '00000000-0000-0000-0000-000000000010', '00000000-0000-0000-0000-000000000020');
        INSERT INTO page_fetches (id, page_id, crawl_task_id, fetched_at, fetch_mode, status_code, headers) VALUES
            ('00000000-0000-0000-0000-000000000030', '00000000-0000-0000-0000-000000000010', '00000000-0000-0000-0000-000000000021', now(), 'Http', 200, '{}');
        INSERT INTO links (id, source_page_id, target_url, text, first_seen_at, last_seen_at) VALUES
            ('00000000-0000-0000-0000-000000000040', '00000000-0000-0000-0000-000000000010', 'https://old.example/', 'home', now(), now());
        INSERT INTO documents (id, page_id, kind, first_seen_at) VALUES
            ('00000000-0000-0000-0000-000000000050', '00000000-0000-0000-0000-000000000010', 'Documentation', now());
        INSERT INTO document_versions (id, document_id, content_hash, captured_at, title, site_fields, version_number) VALUES
            ('00000000-0000-0000-0000-000000000060', '00000000-0000-0000-0000-000000000050', repeat('a', 64), now(), 'x', '{"site":"testsite"}', 1);
        UPDATE documents SET current_version_id = '00000000-0000-0000-0000-000000000060' WHERE id = '00000000-0000-0000-0000-000000000050';
        INSERT INTO content_blocks (id, ordinal, document_version_id, block_type, kind, text) VALUES
            ('00000000-0000-0000-0000-000000000070', 0, '00000000-0000-0000-0000-000000000060', 'content', 'Paragraph', 'x');
        INSERT INTO metrics_snapshots (id, document_id, crawl_task_id, captured_at, downloads) VALUES
            ('00000000-0000-0000-0000-000000000080', '00000000-0000-0000-0000-000000000050', '00000000-0000-0000-0000-000000000021', now(), 1);
        INSERT INTO document_rejections (id, crawl_task_id, page_id, site_id, url, reasons, rejected_at) VALUES
            ('00000000-0000-0000-0000-000000000090', '00000000-0000-0000-0000-000000000020', '00000000-0000-0000-0000-000000000010', '{old}',
             'https://old.example/listing', ARRAY['x'], now());
        INSERT INTO dead_letter_entries (id, crawl_task_id, site_id, url, last_error, attempt_count, dead_lettered_at) VALUES
            ('00000000-0000-0000-0000-0000000000a0', '00000000-0000-0000-0000-000000000020', '{old}', 'https://old.example/', 'x', 1, now());
        """;

    private static ScraperDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<ScraperDbContext>().UseNpgsql(connection).Options);

    private static Task AdminAsync(string sql) => ExecuteAsync(PostgresDatabase.AdminConnectionString!, sql);

    /// <summary>Plain Npgsql, so JSON literals such as <c>'{}'</c> aren't read as format placeholders.</summary>
    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
