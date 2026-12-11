using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Scraper.Application.Ai;
using Scraper.Application.Content;
using Scraper.Application.Crawling;
using Scraper.Domain.Ai;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Crawling;
using Scraper.Infrastructure.Messaging;
using Scraper.Infrastructure.Persistence;
using Scraper.Infrastructure.Persistence.Stores;

namespace Scraper.Infrastructure.Tests;

/// <summary>
/// Index jobs against real PostgreSQL and pgvector (P16b): the embedding cache, version 2 of a page, the
/// <c>--reindex</c> backfill, index dead letters and the chunk search vector. The model is a fake that records what it
/// was asked to embed.
/// </summary>
public sealed class PostgresIndexingTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const string Model = "nomic-embed-text";
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly RecordingGenerator _generator = new();

    [PostgresFact]
    public async Task A_new_version_is_reported_once_for_its_index_job()
    {
        var url = NewUrl();
        var completion = await CompletionAsync(url, ["Alpha.", "Beta.", "Gamma."], T0);

        var first = await Store().CompleteTaskAsync(completion, CancellationToken.None);
        var second = await Store().CompleteTaskAsync(completion, CancellationToken.None); // redelivered
        var unchanged = await Store().CompleteTaskAsync(await CompletionAsync(url, ["Alpha.", "Beta.", "Gamma."], T0.AddHours(1)), CancellationToken.None);

        Assert.NotNull(first.NewVersionId);
        Assert.Null(second.NewVersionId);
        Assert.Null(unchanged.NewVersionId);
        Assert.Equal(first.NewVersionId, await Store().GetPageVersionAsync(completion.Message.TaskId, CancellationToken.None));
    }

    [PostgresFact]
    public async Task Version_two_embeds_only_its_changed_chunks_and_leaves_other_pages_alone()
    {
        var pageA = NewUrl();
        var pageB = NewUrl();
        var a1 = await WriteAsync(pageA, [Long("alpha"), Long("beta"), Long("gamma")], T0);
        var b1 = await WriteAsync(pageB, [Long("delta"), Long("epsilon")], T0);
        await IndexAsync(a1);
        await IndexAsync(b1);
        var bEmbeddings = await EmbeddingCountAsync(b1);
        _generator.Inputs.Clear();

        var a2 = await WriteAsync(pageA, [Long("alpha"), Long("changed"), Long("gamma")], T0.AddHours(1));
        await IndexAsync(a2);

        var newHashes = (await HashesAsync(a2)).Except(await HashesAsync(a1)).Order().ToList();
        Assert.NotEmpty(newHashes);
        Assert.True(newHashes.Count < (await HashesAsync(a2)).Count); // unchanged sections are cache hits
        Assert.Equal(newHashes, _generator.Inputs.Select(input => ContentHash.Compute(input[IndexVersion.DocumentPrefix.Length..]).Value).Order());
        Assert.Equal([a2], await CurrentVersionsAsync(pageA));
        Assert.Equal(0, await UnembeddedCurrentChunksAsync(pageA));
        Assert.Equal(bEmbeddings, await EmbeddingCountAsync(b1));
        Assert.Equal([b1], await CurrentVersionsAsync(pageB));
    }

    [PostgresFact]
    public async Task Saving_the_same_hash_twice_keeps_one_row()
    {
        var hash = ContentHash.Compute(Guid.NewGuid().ToString()).Value;
        var vector = RecordingGenerator.VectorFor(hash);

        await new PostgresEmbeddingStore(database.CreateContext()).SaveAsync(Model, [new ChunkEmbedding(hash, vector)], CancellationToken.None);
        await new PostgresEmbeddingStore(database.CreateContext()).SaveAsync(Model, [new ChunkEmbedding(hash, vector)], CancellationToken.None);

        await using var db = database.CreateContext();
        Assert.Equal(1, (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM embeddings WHERE model = {Model} AND content_hash = {hash}
            """).ToListAsync()).Single());
    }

    [PostgresFact]
    public async Task Reindex_enqueues_only_current_versions_with_unembedded_chunks_and_nothing_the_second_time()
    {
        var indexed = await WriteAsync(NewUrl(), [Long("indexed")], T0);
        var pending = await WriteAsync(NewUrl(), [Long("pending")], T0);
        await IndexAsync(indexed);

        var first = await ReindexAsync();
        Assert.Contains(pending, first);
        Assert.DoesNotContain(indexed, first);

        foreach (var versionId in first)
        {
            await IndexAsync(versionId);
        }
        Assert.Empty(await ReindexAsync());
    }

    [PostgresFact]
    public async Task An_index_dead_letter_names_its_page_is_kept_once_and_is_retried_once()
    {
        var url = NewUrl();
        var versionId = await WriteAsync(url, [Long("alpha")], T0);
        var job = new IndexJobMessage(versionId, 5);

        await Store().RecordIndexDeadLetterAsync(new IndexDeadLetterNotice(job, "first"), T0, CancellationToken.None);
        await Store().RecordIndexDeadLetterAsync(new IndexDeadLetterNotice(job, "gave up after 5 attempts: connection refused"), T0.AddMinutes(1), CancellationToken.None);

        await using var db = database.CreateContext();
        var entry = await db.DeadLetterEntries.AsNoTracking().SingleAsync(d => d.DocumentVersionId == versionId);
        Assert.Equal((DeadLetterKind.Index, null, "testsite", url, "gave up after 5 attempts: connection refused", 5),
            (entry.Kind, entry.CrawlTaskId, entry.SiteId, entry.Url?.Value, entry.LastError, entry.AttemptCount));

        var first = await Store().ResetDeadLetterAsync(entry.Id, T0.AddMinutes(2), CancellationToken.None);
        var second = await Store().ResetDeadLetterAsync(entry.Id, T0.AddMinutes(3), CancellationToken.None);

        Assert.Equal(new IndexJobMessage(versionId, 1), Assert.IsType<RetryDeadLetterResult.RequeuedIndex>(first).Message);
        Assert.IsType<RetryDeadLetterResult.AlreadyRetried>(second);
        Assert.Equal(T0.AddMinutes(2), (await db.DeadLetterEntries.AsNoTracking().SingleAsync(d => d.Id == entry.Id)).RetriedAt);
    }

    [PostgresFact]
    public async Task A_dead_letter_with_both_a_task_and_a_version_is_refused()
    {
        var completion = await CompletionAsync(NewUrl(), [Long("beta")], T0);
        var versionId = (await Store().CompleteTaskAsync(completion, CancellationToken.None)).NewVersionId!.Value;

        await using var db = database.CreateContext();
        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dead_letter_entries (id, kind, crawl_task_id, document_version_id, site_id, url, last_error, attempt_count, dead_lettered_at)
            VALUES ({Guid.CreateVersion7()}, 'Index', {completion.Message.TaskId}, {versionId}, 'testsite', 'http://testsite:8080/x', 'e', 1, now())
            """));
        Assert.Equal("ck_dead_letter_entries_kind", refused.ConstraintName);
    }

    [PostgresFact]
    public async Task A_chunk_is_found_by_a_word_of_its_text_through_the_view()
    {
        var url = NewUrl();
        await WriteAsync(url, [Long("zeppelin")], T0);

        await using var db = database.CreateContext();
        var matches = (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM current_chunks
            WHERE source_url = {url} AND search_vector @@ plainto_tsquery('english', 'zeppelins')
            """).ToListAsync()).Single();
        Assert.True(matches > 0); // stemmed: "zeppelins" finds "zeppelin"
    }

    /// <summary>
    /// Ollama down, to the end: the job retries through a real retry tier, gives up, lands in <c>index.dead</c>, and its
    /// dead letter becomes a <c>/dlq</c> row. Drives the pieces the two worker consumers call, in their order.
    /// </summary>
    [RabbitPostgresFact]
    public async Task Ollama_down_retries_then_reaches_the_dead_letter_queue_and_the_dlq_table()
    {
        var versionId = await WriteAsync(NewUrl(), [Long("gamma")], T0);
        var tier = TimeSpan.FromSeconds(1);
        await using var rabbit = new TestRabbit();
        await using var connection = new RabbitMqConnection(TestRabbit.Factory());
        await using (var channel = await (await rabbit.ConnectAsync()).CreateChannelAsync())
        {
            await rabbit.Topology.DeclareCoreAsync(channel, CancellationToken.None);
            await rabbit.Topology.DeclareRetryTiersAsync(channel, [tier], CancellationToken.None);
        }
        var queue = new RabbitMqIndexQueue(connection, rabbit.Topology);
        var index = new IndexVersion(
            new PostgresEmbeddingStore(database.CreateContext()), new DownGenerator(), new NullLedger(), queue, new EmbeddingModel(Model, 768),
            new RetryPolicy(new RetryOptions(maxAttempts: 2, delays: [tier])), new FailureClassifier(), TimeProvider.System);

        var first = await index.HandleAsync(new IndexJobMessage(versionId, 1), CancellationToken.None);
        var retry = Assert.IsType<TaskDisposition.Retry>(first);
        await queue.PublishRetryAsync(new IndexJobMessage(versionId, 1), retry.Delay, retry.Error, CancellationToken.None);
        var redelivered = RabbitMqIndexQueue.Deserialize(await TakeAsync(rabbit, rabbit.Topology.WorkQueue));

        var second = await index.HandleAsync(redelivered, CancellationToken.None);
        var deadLetter = Assert.IsType<TaskDisposition.DeadLetter>(second);
        await queue.PublishDeadLetterAsync(redelivered, deadLetter.Reason, CancellationToken.None);
        var dead = RabbitMqIndexQueue.Deserialize(await TakeAsync(rabbit, rabbit.Topology.DeadLetterQueue));

        await new RecordDeadLetter(Store(), TimeProvider.System).ExecuteIndexAsync(new IndexDeadLetterNotice(dead, deadLetter.Reason), CancellationToken.None);

        Assert.Equal(new IndexJobMessage(versionId, 2), dead);
        await using var db = database.CreateContext();
        var entry = await db.DeadLetterEntries.AsNoTracking().SingleAsync(d => d.DocumentVersionId == versionId);
        Assert.Equal((DeadLetterKind.Index, 2, null), (entry.Kind, entry.AttemptCount, entry.RetriedAt));
        Assert.Contains("Ollama", entry.LastError, StringComparison.Ordinal);
    }

    private static async Task<ReadOnlyMemory<byte>> TakeAsync(TestRabbit rabbit, string queueName)
    {
        await rabbit.WaitForCountAsync(queueName, 1, TimeSpan.FromSeconds(10));
        await using var channel = await (await rabbit.ConnectAsync()).CreateChannelAsync();
        var delivery = await channel.BasicGetAsync(queueName, autoAck: true);
        return delivery!.Body.ToArray();
    }

    private async Task<List<Guid>> ReindexAsync()
    {
        var queue = new RecordingIndexQueue();
        await using var db = database.CreateContext();
        await new IndexBackfill(db, new ChunkBackfill(db, NullLogger<ChunkBackfill>.Instance), queue, new EmbeddingModel(Model, 768),
            NullLogger<IndexBackfill>.Instance).RunAsync(CancellationToken.None);
        Assert.All(queue.Published, m => Assert.Equal(1, m.Attempt));
        return [.. queue.Published.Select(m => m.DocumentVersionId)];
    }

    private async Task IndexAsync(Guid versionId)
    {
        var index = new IndexVersion(
            new PostgresEmbeddingStore(database.CreateContext()), _generator, new NullLedger(), new RecordingIndexQueue(), new EmbeddingModel(Model, 768),
            new RetryPolicy(RetryOptions.Default), new FailureClassifier(), TimeProvider.System);
        Assert.Same(TaskDisposition.Ack, await index.HandleAsync(new IndexJobMessage(versionId, 1), CancellationToken.None));
    }

    private async Task<Guid> WriteAsync(string url, IReadOnlyList<string> paragraphs, DateTimeOffset at) =>
        (await Store().CompleteTaskAsync(await CompletionAsync(url, paragraphs, at), CancellationToken.None)).NewVersionId!.Value;

    private async Task<List<string>> HashesAsync(Guid versionId)
    {
        await using var db = database.CreateContext();
        return await db.Database.SqlQuery<string>($"""
            SELECT DISTINCT content_hash AS "Value" FROM chunks WHERE document_version_id = {versionId}
            """).ToListAsync();
    }

    private async Task<int> EmbeddingCountAsync(Guid versionId)
    {
        await using var db = database.CreateContext();
        return (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM embeddings e
            WHERE e.model = {Model} AND e.content_hash IN (SELECT content_hash FROM chunks WHERE document_version_id = {versionId})
            """).ToListAsync()).Single();
    }

    private async Task<List<Guid>> CurrentVersionsAsync(string url)
    {
        await using var db = database.CreateContext();
        return await db.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT document_version_id AS "Value" FROM current_chunks WHERE source_url = {url}
            """).ToListAsync();
    }

    private async Task<int> UnembeddedCurrentChunksAsync(string url)
    {
        await using var db = database.CreateContext();
        return (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM current_chunks c
            WHERE c.source_url = {url} AND NOT EXISTS (SELECT 1 FROM embeddings e WHERE e.model = {Model} AND e.content_hash = c.content_hash)
            """).ToListAsync()).Single();
    }

    private PostgresCrawlStore Store() => new(database.CreateContext());

    private static string NewUrl() => $"http://testsite:8080/editable/{Guid.NewGuid():N}";

    /// <summary>A section body of about 400 estimated tokens: the structure chunker keeps each such section in its own chunk.</summary>
    private static string Long(string word) =>
        string.Join(' ', Enumerable.Range(1, 40).Select(i => $"The {word} step number {i} runs a Jenkins pipeline stage."));

    private async Task<TaskCompletion> CompletionAsync(string url, IReadOnlyList<string> paragraphs, DateTimeOffset at)
    {
        var job = CrawlJob.Request("testsite", CrawlMode.Incremental, T0);
        job.Start(T0);
        var task = CrawlTask.Enqueue(job.Id, NormalizedUrl.Create(url), 0, T0);
        await Store().CreateJobAsync(job, [task], CancellationToken.None);

        List<Block> blocks = [ContentBlock.Heading("Indexed page", 1)];
        foreach (var (paragraph, i) in paragraphs.Select((p, i) => (p, i)))
        {
            blocks.Add(ContentBlock.Heading($"Section {i + 1}", 2));
            blocks.Add(ContentBlock.Paragraph(paragraph));
        }
        var candidate = new DocumentCandidate(
            "testsite", NormalizedUrl.Create(url), DocumentKind.Page, "Indexed page", null, new TestSiteFields(), blocks, null, at);
        var valid = Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate)).Document;
        return new TaskCompletion(
            new CrawlTaskMessage(task.Id, job.Id, "testsite", url, 0, 1),
            TaskOutcome.Succeeded,
            new FetchResult(200, new Dictionary<string, string> { ["content-type"] = "text/html" }, "<html></html>", null, null, null, null, TimeSpan.Zero),
            FetchMode.Http, [], [], null, at, new TaskContent.Document(valid));
    }

    /// <summary>Records every input and returns a 768-dimension vector derived from it.</summary>
    private sealed class RecordingGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<string> Inputs { get; } = [];

        public static float[] VectorFor(string text)
        {
            var random = new Random(text.GetHashCode(StringComparison.Ordinal));
            return [.. Enumerable.Range(0, 768).Select(_ => (float)random.NextDouble() + 0.01f)];
        }

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            var inputs = values.ToList();
            Inputs.AddRange(inputs);
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(inputs.Select(i => new Embedding<float>(VectorFor(i)))));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    /// <summary>Ollama stopped: every call fails as a refused connection does.</summary>
    private sealed class DownGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Ollama is not answering: connection refused");

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private sealed class RecordingIndexQueue : IIndexQueue
    {
        public List<IndexJobMessage> Published { get; } = [];

        public Task PublishAsync(IReadOnlyList<IndexJobMessage> messages, CancellationToken cancellationToken)
        {
            Published.AddRange(messages);
            return Task.CompletedTask;
        }
    }

    private sealed class NullLedger : IModelCallLedger
    {
        public Task RecordAsync(ModelCall call, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
