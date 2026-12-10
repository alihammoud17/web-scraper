using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Scraper.Application.Content;
using Scraper.Application.Content.Chunking;
using Scraper.Application.Crawling;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Persistence.Stores;

namespace Scraper.Infrastructure.Tests;

/// <summary>
/// Documents, versions, blocks, metrics and rejections written in the completion transaction (real PostgreSQL). Each
/// test crawls one URL through several jobs, the way repeated crawls do.
/// </summary>
public sealed class PostgresContentStoreTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task Completing_the_same_task_twice_stores_one_document_version_and_metrics_row()
    {
        var url = NewUrl();
        var completion = await CompletionAsync(url, "Original content.", T0, new ContentMetrics(Likes: 964, Views: 22));

        await Store().CompleteTaskAsync(completion, CancellationToken.None);
        await Store().CompleteTaskAsync(completion, CancellationToken.None); // redelivered

        var (document, versions) = await LoadAsync(url);
        var version = Assert.Single(versions);
        Assert.Equal(1, version.VersionNumber);
        Assert.Equal(version.Id, document.CurrentVersionId);
        Assert.Equal(T0, version.CapturedAt);
        Assert.Equal(T0, document.LastProcessedAt);
        Assert.NotEqual(Guid.Empty, document.Id);
        await using var db = database.CreateContext();
        Assert.Equal(1, await db.MetricsSnapshots.CountAsync(m => m.DocumentId == document.Id));
    }

    [PostgresFact]
    public async Task Blocks_are_stored_in_order_with_their_types_and_table_cells()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Original content.", T0), CancellationToken.None);

        var blocks = Assert.Single((await LoadAsync(url)).Versions).Blocks.OrderBy(b => b.Ordinal).ToList();

        Assert.Equal([0, 1, 2, 3], blocks.Select(b => b.Ordinal));
        Assert.Equal(ContentBlockKind.Heading, Assert.IsType<ContentBlock>(blocks[0]).Kind);
        Assert.Equal("Original content.", Assert.IsType<ContentBlock>(blocks[1]).Text);
        var table = Assert.IsType<TableBlock>(blocks[2]);
        Assert.Equal("Specs", table.Caption);
        Assert.Equal(["Spec", "Value"], table.Header);
        Assert.Equal(["Retries", "2"], Assert.Single(table.Rows));
        Assert.Equal(["first", "second"], Assert.IsType<ContentBlock>(blocks[3]).ListItems);
    }

    [PostgresFact]
    public async Task Changed_content_adds_version_two_and_keeps_version_one()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Original content.", T0), CancellationToken.None);
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Changed content.", T0.AddMinutes(5)), CancellationToken.None);

        var (document, versions) = await LoadAsync(url);

        Assert.Equal([1, 2], versions.Select(v => v.VersionNumber));
        Assert.Equal(versions[1].Id, document.CurrentVersionId);
        Assert.NotEqual(versions[0].ContentHash, versions[1].ContentHash);
    }

    [PostgresFact]
    public async Task A_changed_download_count_adds_a_metrics_snapshot_but_no_version()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Same content.", T0, new ContentMetrics(Likes: 964, Views: 22)), CancellationToken.None);
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Same content.", T0.AddHours(1), new ContentMetrics(Likes: 1250, Views: 30)), CancellationToken.None);

        var (document, versions) = await LoadAsync(url);

        Assert.Single(versions);
        await using var db = database.CreateContext();
        Assert.Equal([964L, 1250L], await db.MetricsSnapshots.Where(m => m.DocumentId == document.Id).OrderBy(m => m.CapturedAt).Select(m => m.Likes!.Value).ToListAsync());
    }

    [PostgresFact]
    public async Task A_revert_points_back_to_version_one_without_a_third_version()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Text A.", T0), CancellationToken.None);
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Text B.", T0.AddMinutes(1)), CancellationToken.None);
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Text A.", T0.AddMinutes(2)), CancellationToken.None);

        var (document, versions) = await LoadAsync(url);

        Assert.Equal([1, 2], versions.Select(v => v.VersionNumber));
        Assert.Equal(versions[0].Id, document.CurrentVersionId);
        Assert.Equal(T0.AddMinutes(2), document.LastProcessedAt);
    }

    [PostgresFact]
    public async Task An_older_fetch_committing_after_a_newer_one_does_not_move_the_current_version()
    {
        var url = NewUrl();
        var older = await CompletionAsync(url, "Old text.", T0);
        var newer = await CompletionAsync(url, "New text.", T0.AddMinutes(10));

        await Store().CompleteTaskAsync(newer, CancellationToken.None);
        await Store().CompleteTaskAsync(older, CancellationToken.None); // lost the race

        var (document, versions) = await LoadAsync(url);
        Assert.Equal("New text.", Assert.IsType<ContentBlock>(Assert.Single(versions).Blocks.Single(b => b.Ordinal == 1)).Text);
        Assert.Equal(versions[0].Id, document.CurrentVersionId);
        Assert.Equal(T0.AddMinutes(10), document.LastProcessedAt);
    }

    [PostgresFact]
    public async Task A_rejection_is_stored_once_and_its_reasons_can_be_counted()
    {
        var url = NewUrl();
        var (job, task) = await NewTaskAsync(url);
        var completion = Completion(job, task, T0, new TaskContent.Rejected(["missing category", "no post blocks"], new string('t', 400)));

        await Store().CompleteTaskAsync(completion, CancellationToken.None);
        await Store().CompleteTaskAsync(completion, CancellationToken.None); // redelivered

        await using var db = database.CreateContext();
        var rejection = await db.DocumentRejections.SingleAsync(r => r.CrawlTaskId == task.Id);
        Assert.Equal(["missing category", "no post blocks"], rejection.Reasons);
        Assert.Equal(300, rejection.Title!.Length); // trimmed to the column size
        var counts = await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM document_rejections, unnest(reasons) r(reason)
            WHERE crawl_task_id = {task.Id} AND r.reason = 'missing category'
            """).ToListAsync();
        Assert.Equal(1, Assert.Single(counts));
        Assert.False(await db.Documents.AnyAsync(d => d.PageId == rejection.PageId)); // a rejected page has no document
    }

    [PostgresFact]
    public async Task A_removed_page_or_a_skipped_task_writes_no_content()
    {
        var url = NewUrl();
        var (job, task) = await NewTaskAsync(url);
        var removed = Completion(job, task, T0, new TaskContent.Document(Valid(url, "Text.", T0)), outcome: TaskOutcome.PageRemoved, status: 404);

        await Store().CompleteTaskAsync(removed, CancellationToken.None);

        await using var db = database.CreateContext();
        Assert.False(await db.Documents.AnyAsync(d => db.Pages.Any(p => p.Id == d.PageId && p.Url == NormalizedUrl.Create(url))));
    }

    [PostgresFact]
    public async Task Concepts_and_reply_and_star_counters_are_stored()
    {
        var url = NewUrl();
        var (job, task) = await NewTaskAsync(url);
        var valid = Valid(url, "Build with Maven in Docker.", T0, new ContentMetrics(Likes: 4, Replies: 3, Stars: 12));

        await Store().CompleteTaskAsync(Completion(job, task, T0, new TaskContent.Document(valid)), CancellationToken.None);

        var (document, versions) = await LoadAsync(url);
        Assert.Equal(["docker", "maven"], Assert.Single(versions).Concepts);
        await using var db = database.CreateContext();
        var snapshot = await db.MetricsSnapshots.SingleAsync(m => m.DocumentId == document.Id);
        Assert.Equal((4L, 3L, 12L), (snapshot.Likes!.Value, snapshot.Replies!.Value, snapshot.Stars!.Value));
    }

    [PostgresFact]
    public async Task Known_page_urls_include_removed_pages_only_for_that_site_and_honour_the_limit()
    {
        var live = NewUrl();
        var gone = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(live, "Here.", T0), CancellationToken.None);
        var (job, task) = await NewTaskAsync(gone);
        await Store().CompleteTaskAsync(Completion(job, task, T0, new TaskContent.None(), outcome: TaskOutcome.PageRemoved, status: 410), CancellationToken.None);

        var known = await Store().GetKnownPageUrlsAsync("testsite", 10_000, CancellationToken.None);

        Assert.Contains(NormalizedUrl.Create(live), known);
        Assert.Contains(NormalizedUrl.Create(gone), known); // removed pages are re-checked, so they can come back
        Assert.Empty(await Store().GetKnownPageUrlsAsync("jenkins-io", 10, CancellationToken.None));
        Assert.Single(await Store().GetKnownPageUrlsAsync("testsite", 1, CancellationToken.None));
    }

    private PostgresCrawlStore Store() => new(database.CreateContext());

    private static string NewUrl() => $"http://testsite:8080/editable/{Guid.NewGuid():N}";

    [PostgresFact]
    public async Task A_new_version_gets_its_weighted_search_vector_in_the_same_write()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Original content.", T0), CancellationToken.None);

        var version = Assert.Single((await LoadAsync(url)).Versions);
        var vector = await SearchVectorAsync(version.Id);

        Assert.NotNull(vector);
        Assert.Contains("'edit':1A", vector, StringComparison.Ordinal);      // title "Editable page": weight A
        Assert.Contains("'origin':", vector, StringComparison.Ordinal);      // paragraph: weight C (shown without a letter)
        Assert.Contains("'retri':", vector, StringComparison.Ordinal);       // a table cell is searchable too
    }

    [PostgresFact]
    public async Task Unchanged_content_leaves_the_vector_alone_and_the_backfill_function_gives_the_same_vector()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Same content.", T0), CancellationToken.None);
        var version = Assert.Single((await LoadAsync(url)).Versions);
        var before = await SearchVectorAsync(version.Id);

        await Store().CompleteTaskAsync(await CompletionAsync(url, "Same content.", T0.AddHours(1)), CancellationToken.None);
        await using var db = database.CreateContext();
        var recomputed = (await db.Database.SqlQuery<string>(
            $"SELECT document_search_vector({version.Id})::text AS \"Value\"").ToListAsync()).Single();

        Assert.Single((await LoadAsync(url)).Versions);
        Assert.Equal(before, await SearchVectorAsync(version.Id));
        Assert.Equal(before, recomputed); // the migration's backfill and the store use this one function
    }

    [PostgresFact]
    public async Task A_new_version_is_chunked_by_both_chunkers_once_and_an_unchanged_recrawl_adds_no_chunks()
    {
        var url = NewUrl();
        var completion = await CompletionAsync(url, "Original content.", T0);
        await Store().CompleteTaskAsync(completion, CancellationToken.None);
        await Store().CompleteTaskAsync(completion, CancellationToken.None); // redelivered
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Original content.", T0.AddHours(1)), CancellationToken.None);

        var (document, versions) = await LoadAsync(url);
        var version = Assert.Single(versions);
        await using var db = database.CreateContext();
        var chunks = await db.Chunks.AsNoTracking().Where(c => c.DocumentVersionId == version.Id).OrderBy(c => c.Chunker).ThenBy(c => c.Ordinal).ToListAsync();
        Assert.Equal([ChunkerKind.Structure, ChunkerKind.SentenceWindow], chunks.Select(c => c.Chunker).Distinct().Order());
        var structure = chunks.First(c => c.Chunker == ChunkerKind.Structure);
        Assert.Equal(document.Id, structure.DocumentId);
        Assert.Equal("testsite", structure.SiteId);
        Assert.Equal(NormalizedUrl.Create(url), structure.SourceUrl);
        Assert.StartsWith("Editable page\n\n# Editable page", structure.EmbedText, StringComparison.Ordinal);
        Assert.Contains("| Retries | 2 |", structure.Text, StringComparison.Ordinal);
        Assert.Equal(ContentHash.Compute(structure.EmbedText), structure.ContentHash);
        var expected = DocumentChunks.Create(version, "testsite", NormalizedUrl.Create(url)).OrderBy(c => c.Chunker.ToString(), StringComparer.Ordinal).ThenBy(c => c.Ordinal);
        Assert.Equal(expected.Select(c => (c.Chunker, c.Ordinal, c.ContentHash)), chunks.Select(c => (c.Chunker, c.Ordinal, c.ContentHash)));
    }

    [PostgresFact]
    public async Task Current_chunks_holds_only_the_current_version_of_a_page_that_is_not_removed()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Text A.", T0), CancellationToken.None);
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Text B.", T0.AddMinutes(1)), CancellationToken.None);
        var (_, versions) = await LoadAsync(url);

        Assert.Equal([versions[1].Id], await CurrentChunkVersionsAsync(versions));
        await using (var db = database.CreateContext())
        {
            Assert.True(await db.Chunks.AnyAsync(c => c.DocumentVersionId == versions[0].Id)); // older chunks are kept, just not retrieved
        }

        var (job, task) = await NewTaskAsync(url);
        await Store().CompleteTaskAsync(Completion(job, task, T0.AddMinutes(2), new TaskContent.None(), outcome: TaskOutcome.PageRemoved, status: 404), CancellationToken.None);

        Assert.Empty(await CurrentChunkVersionsAsync(versions));
    }

    [PostgresFact]
    public async Task The_backfill_chunks_a_current_version_without_chunks_once()
    {
        var url = NewUrl();
        await Store().CompleteTaskAsync(await CompletionAsync(url, "Stored before P16a.", T0), CancellationToken.None);
        var version = Assert.Single((await LoadAsync(url)).Versions);
        await using (var db = database.CreateContext())
        {
            // Test setup only: a version as it was stored before P16a, without chunks.
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM chunks WHERE document_version_id = {version.Id}");
        }

        await using (var db = database.CreateContext())
        {
            Assert.Equal(1, await new ChunkBackfill(db, NullLogger<ChunkBackfill>.Instance).RunAsync(CancellationToken.None));
        }
        await using (var db = database.CreateContext())
        {
            Assert.Equal(0, await new ChunkBackfill(db, NullLogger<ChunkBackfill>.Instance).RunAsync(CancellationToken.None));
            var hashes = await db.Chunks.Where(c => c.DocumentVersionId == version.Id).OrderBy(c => c.Chunker).ThenBy(c => c.Ordinal).Select(c => c.ContentHash).ToListAsync();
            var expected = DocumentChunks.Create(version, "testsite", NormalizedUrl.Create(url)).OrderBy(c => c.Chunker.ToString(), StringComparer.Ordinal).ThenBy(c => c.Ordinal);
            Assert.Equal(expected.Select(c => c.ContentHash), hashes); // ORDER BY chunker sorts the stored text
        }
    }

    private async Task<List<Guid>> CurrentChunkVersionsAsync(List<DocumentVersion> versions)
    {
        await using var db = database.CreateContext();
        Guid[] ids = [.. versions.Select(v => v.Id)];
        return await db.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT document_version_id AS "Value" FROM current_chunks WHERE document_version_id = ANY({ids})
            """).ToListAsync();
    }

    private async Task<string?> SearchVectorAsync(Guid versionId)
    {
        await using var db = database.CreateContext();
        return (await db.Database.SqlQuery<string?>(
            $"SELECT search_vector::text AS \"Value\" FROM document_versions WHERE id = {versionId}").ToListAsync()).Single();
    }

    private async Task<TaskCompletion> CompletionAsync(string url, string text, DateTimeOffset at, ContentMetrics? metrics = null)
    {
        var (job, task) = await NewTaskAsync(url);
        return Completion(job, task, at, new TaskContent.Document(Valid(url, text, at, metrics)));
    }

    /// <summary>A new job with one task for exactly this URL (a later crawl of the same page).</summary>
    private async Task<(CrawlJob Job, CrawlTask Task)> NewTaskAsync(string url)
    {
        var job = CrawlJob.Request("testsite", CrawlMode.Incremental, T0);
        job.Start(T0);
        var task = CrawlTask.Enqueue(job.Id, NormalizedUrl.Create(url), 0, T0);
        await Store().CreateJobAsync(job, [task], CancellationToken.None);
        return (job, task);
    }

    private static TaskCompletion Completion(
        CrawlJob job, CrawlTask task, DateTimeOffset at, TaskContent content, TaskOutcome outcome = TaskOutcome.Succeeded, int status = 200) =>
        new(
            new CrawlTaskMessage(task.Id, job.Id, "testsite", task.Url.Value, 0, 1),
            outcome,
            new FetchResult(status, new Dictionary<string, string> { ["content-type"] = "text/html" }, "<html></html>", "\"v1\"", null, null, null, TimeSpan.Zero),
            FetchMode.Http, [], [], null, at, content);

    private static ValidDocument Valid(string url, string text, DateTimeOffset at, ContentMetrics? metrics = null)
    {
        var candidate = new DocumentCandidate(
            "testsite", NormalizedUrl.Create(url), DocumentKind.Page, "Editable page", null, new TestSiteFields(),
            [
                ContentBlock.Heading("Editable page", 1),
                ContentBlock.Paragraph(text),
                new TableBlock("Specs", ["Spec", "Value"], [["Retries", "2"]]),
                ContentBlock.List(["first", "second"], ordered: false),
            ],
            metrics, at);
        return Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate)).Document;
    }

    private async Task<(Document Document, List<DocumentVersion> Versions)> LoadAsync(string url)
    {
        await using var db = database.CreateContext();
        var pageId = await db.Pages.Where(p => p.Url == NormalizedUrl.Create(url)).Select(p => p.Id).SingleAsync();
        var document = await db.Documents.AsNoTracking().SingleAsync(d => d.PageId == pageId);
        var versions = await db.DocumentVersions.AsNoTracking().Include(v => v.Blocks)
            .Where(v => v.DocumentId == document.Id).OrderBy(v => v.VersionNumber).ToListAsync();
        return (document, versions);
    }
}
