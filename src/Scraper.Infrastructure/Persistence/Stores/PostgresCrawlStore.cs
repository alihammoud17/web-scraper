using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Scraper.Application.Ai;
using Scraper.Application.Content;
using Scraper.Application.Content.Chunking;
using Scraper.Application.Crawling;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Stores;

/// <summary>
/// <see cref="ICrawlStore"/> on PostgreSQL. Every write is an <c>INSERT … ON CONFLICT</c> on a natural key
/// or a guarded <c>UPDATE … WHERE status …</c>, so running the same task twice leaves the same rows
/// (ADR 0010, ADR 0012). Statuses are stored as their enum names.
/// </summary>
public sealed class PostgresCrawlStore(ScraperDbContext db) : ICrawlStore
{
    private static readonly string[] TerminalStatuses = [.. CrawlTask.TerminalStatuses.Select(s => s.ToString())];

    private static readonly string[] PendingStatuses =
        [nameof(CrawlTaskStatus.Queued), nameof(CrawlTaskStatus.InProgress), nameof(CrawlTaskStatus.Failed)];

    public async Task CreateJobAsync(CrawlJob job, IReadOnlyList<CrawlTask> seeds, CancellationToken cancellationToken)
    {
        db.CrawlJobs.Add(job);
        db.CrawlTasks.AddRange(seeds);
        await db.SaveChangesAsync(cancellationToken); // one transaction
    }

    public Task MarkJobFailedAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_jobs SET status = {nameof(CrawlJobStatus.Failed)}, finished_at = now()
            WHERE id = {jobId} AND status IN ({nameof(CrawlJobStatus.Pending)}, {nameof(CrawlJobStatus.Running)})
            """, cancellationToken);

    public async Task<bool> TryStartTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_tasks SET status = {nameof(CrawlTaskStatus.InProgress)}, attempt_count = attempt_count + 1
            WHERE id = {taskId} AND NOT (status = ANY ({TerminalStatuses}))
            """, cancellationToken) == 1;

    public async Task<TaskContext> GetTaskContextAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQuery<ContextRow>($"""
            SELECT j.status AS job_status, j.mode AS mode, p.e_tag AS e_tag, p.last_modified AS last_modified
            FROM crawl_tasks t
            JOIN crawl_jobs j ON j.id = t.crawl_job_id
            LEFT JOIN pages p ON p.site_id = j.site_id AND p.url = t.url
            WHERE t.id = {taskId}
            """).ToListAsync(cancellationToken);
        var row = rows.Single();
        return new TaskContext(Enum.Parse<CrawlJobStatus>(row.JobStatus), Enum.Parse<CrawlMode>(row.Mode), row.ETag, row.LastModified);
    }

    public async Task<TaskCommitted> CompleteTaskAsync(TaskCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);
        var message = completion.Message;
        Guid? newVersionId = null;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            Guid? pageId = null;
            if (completion.Outcome != TaskOutcome.Skipped && completion.Result is { } result)
            {
                pageId = await UpsertPageAsync(message, result, completion.At, cancellationToken);
                await InsertFetchAsync(pageId.Value, completion, result, cancellationToken);
                await UpsertLinksAsync(pageId.Value, completion.Links, completion.At, cancellationToken);
                newVersionId = await WriteContentAsync(pageId.Value, completion, cancellationToken);
            }
            await InsertChildrenAsync(message, completion.Children, completion.At, cancellationToken);

            var status = completion.Outcome == TaskOutcome.Skipped ? CrawlTaskStatus.Skipped : CrawlTaskStatus.Succeeded;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE crawl_tasks
                SET status = {status.ToString()}, page_id = COALESCE({pageId}, page_id), last_error = {completion.SkipReason}, completed_at = {completion.At}
                WHERE id = {message.TaskId}
                """, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return new TaskCommitted(await GetQueuedChildrenAsync(message.TaskId, cancellationToken), newVersionId);
    }

    public async Task<Guid?> GetPageVersionAsync(Guid taskId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<Guid?>($"""
            SELECT d.current_version_id AS "Value"
            FROM crawl_tasks t
            JOIN crawl_jobs j ON j.id = t.crawl_job_id
            JOIN pages p ON p.site_id = j.site_id AND p.url = t.url
            JOIN documents d ON d.page_id = p.id
            WHERE t.id = {taskId}
            """).ToListAsync(cancellationToken)).SingleOrDefault();

    public async Task<IReadOnlyList<CrawlTaskMessage>> GetQueuedChildrenAsync(Guid parentTaskId, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQuery<ChildRow>($"""
            SELECT t.id AS task_id, t.crawl_job_id AS job_id, j.site_id AS site_id, t.url AS url, t.depth AS depth
            FROM crawl_tasks t JOIN crawl_jobs j ON j.id = t.crawl_job_id
            WHERE t.discovered_by_task_id = {parentTaskId} AND t.status = {nameof(CrawlTaskStatus.Queued)}
            ORDER BY t.id
            """).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new CrawlTaskMessage(r.TaskId, r.JobId, r.SiteId, r.Url, r.Depth, Attempt: 1))];
    }

    public Task RecordRetryAsync(Guid taskId, string error, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_tasks SET status = {nameof(CrawlTaskStatus.Failed)}, last_error = {error}
            WHERE id = {taskId} AND NOT (status = ANY ({TerminalStatuses}))
            """, cancellationToken);

    public async Task RecordDeadLetterAsync(DeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var message = notice.Message;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A stale duplicate of a task that already succeeded (or was skipped) is not a failure: record nothing.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dead_letter_entries (id, crawl_task_id, site_id, url, last_error, attempt_count, dead_lettered_at, retried_at)
            SELECT {Guid.CreateVersion7()}, t.id, {message.SiteId}, t.url, {notice.Reason}, {message.Attempt}, {at}, NULL
            FROM crawl_tasks t
            WHERE t.id = {message.TaskId} AND t.status NOT IN ({nameof(CrawlTaskStatus.Succeeded)}, {nameof(CrawlTaskStatus.Skipped)})
            ON CONFLICT (crawl_task_id) DO UPDATE
            SET last_error = excluded.last_error, attempt_count = excluded.attempt_count,
                dead_lettered_at = excluded.dead_lettered_at, retried_at = NULL
            """, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_tasks SET status = {nameof(CrawlTaskStatus.DeadLettered)}, last_error = {notice.Reason}, completed_at = {at}
            WHERE id = {message.TaskId} AND status NOT IN ({nameof(CrawlTaskStatus.Succeeded)}, {nameof(CrawlTaskStatus.Skipped)})
            """, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RecordIndexDeadLetterAsync(IndexDeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        // The site and URL are the version's page, so /dlq's columns mean the same for both kinds.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dead_letter_entries (id, kind, document_version_id, site_id, url, last_error, attempt_count, dead_lettered_at, retried_at)
            SELECT {Guid.CreateVersion7()}, {nameof(DeadLetterKind.Index)}, v.id, p.site_id, p.url, {notice.Reason}, {notice.Message.Attempt}, {at}, NULL
            FROM document_versions v
            JOIN documents d ON d.id = v.document_id
            JOIN pages p ON p.id = d.page_id
            WHERE v.id = {notice.Message.DocumentVersionId}
            ON CONFLICT (document_version_id) DO UPDATE
            SET last_error = excluded.last_error, attempt_count = excluded.attempt_count,
                dead_lettered_at = excluded.dead_lettered_at, retried_at = NULL
            """, cancellationToken);
    }

    public Task RecordQueryDeadLetterAsync(QueryDeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        // A query job runs once (no retries), so a second copy of the same job's dead letter changes nothing.
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dead_letter_entries (id, kind, query_id, query_text, last_error, attempt_count, dead_lettered_at, retried_at)
            VALUES ({Guid.CreateVersion7()}, {nameof(DeadLetterKind.Query)}, {notice.Job.Id}, {notice.Job.Text}, {notice.Reason}, 1, {at}, NULL)
            ON CONFLICT (query_id) DO NOTHING
            """, cancellationToken);
    }

    public async Task<RetryDeadLetterResult> ResetDeadLetterAsync(Guid deadLetterId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var kinds = await db.Database.SqlQuery<string>(
            $"SELECT kind AS \"Value\" FROM dead_letter_entries WHERE id = {deadLetterId}").ToListAsync(cancellationToken);
        if (kinds.SingleOrDefault() == nameof(DeadLetterKind.Query))
        {
            return new RetryDeadLetterResult.NotRetryable();
        }
        var indexEntries = await db.Database.SqlQuery<IndexResetRow>($"""
            SELECT document_version_id AS version_id, retried_at AS retried_at
            FROM dead_letter_entries
            WHERE id = {deadLetterId} AND kind = {nameof(DeadLetterKind.Index)}
            FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (indexEntries.SingleOrDefault() is { } index)
        {
            if (index.RetriedAt is not null)
            {
                return new RetryDeadLetterResult.AlreadyRetried();
            }
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dead_letter_entries SET retried_at = {at} WHERE id = {deadLetterId}", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new RetryDeadLetterResult.RequeuedIndex(new IndexJobMessage(index.VersionId, Attempt: 1));
        }

        var rows = await db.Database.SqlQuery<ResetRow>($"""
            SELECT t.id AS task_id, t.status AS status, t.crawl_job_id AS job_id, j.status AS job_status, j.site_id AS site_id,
                   t.url AS url, t.depth AS depth
            FROM dead_letter_entries d
            JOIN crawl_tasks t ON t.id = d.crawl_task_id
            JOIN crawl_jobs j ON j.id = t.crawl_job_id
            WHERE d.id = {deadLetterId}
            FOR UPDATE OF t
            """).ToListAsync(cancellationToken); // not composed: EF would wrap FOR UPDATE in a subquery
        var task = rows.SingleOrDefault();
        if (task is null)
        {
            return new RetryDeadLetterResult.NotFound();
        }
        var taskId = task.TaskId;
        if (task.JobStatus == nameof(CrawlJobStatus.Cancelled))
        {
            return new RetryDeadLetterResult.JobCancelled(task.JobId);
        }
        var status = Enum.Parse<CrawlTaskStatus>(task.Status);
        if (status != CrawlTaskStatus.DeadLettered)
        {
            return new RetryDeadLetterResult.NotDeadLettered(status);
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_tasks SET status = {nameof(CrawlTaskStatus.Queued)}, attempt_count = 0, completed_at = NULL WHERE id = {taskId}
            """, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dead_letter_entries SET retried_at = {at} WHERE crawl_task_id = {taskId}
            """, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_jobs SET status = {nameof(CrawlJobStatus.Running)}, finished_at = NULL
            WHERE id = {task.JobId} AND status IN ({nameof(CrawlJobStatus.Completed)}, {nameof(CrawlJobStatus.Running)})
            """, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new RetryDeadLetterResult.Requeued(new CrawlTaskMessage(taskId, task.JobId, task.SiteId, task.Url, task.Depth, Attempt: 1));
    }

    public async Task<IReadOnlyList<Domain.Urls.NormalizedUrl>> GetKnownPageUrlsAsync(string siteId, int limit, CancellationToken cancellationToken)
    {
        var urls = await db.Database.SqlQuery<string>(
            $"SELECT url AS \"Value\" FROM pages WHERE site_id = {siteId} ORDER BY first_seen_at, id LIMIT {limit}").ToListAsync(cancellationToken);
        return [.. urls.Select(Domain.Urls.NormalizedUrl.Create)];
    }

    public async Task<CancelCrawlResult> CancelJobAsync(Guid jobId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        // One guarded update: no check-then-update race with a worker completing the job at the same moment.
        var cancelled = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_jobs SET status = {nameof(CrawlJobStatus.Cancelled)}, finished_at = {at}
            WHERE id = {jobId} AND status IN ({nameof(CrawlJobStatus.Pending)}, {nameof(CrawlJobStatus.Running)})
            """, cancellationToken);
        if (cancelled == 1)
        {
            return new CancelCrawlResult.Cancelled();
        }
        var status = await db.CrawlJobs.AsNoTracking().Where(j => j.Id == jobId).Select(j => (CrawlJobStatus?)j.Status).SingleOrDefaultAsync(cancellationToken);
        return status is { } finished ? new CancelCrawlResult.AlreadyFinished(finished) : new CancelCrawlResult.NotFound();
    }

    public async Task<bool> TryCompleteJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE crawl_jobs SET status = {nameof(CrawlJobStatus.Completed)}, finished_at = now()
            WHERE id = {jobId} AND status = {nameof(CrawlJobStatus.Running)}
              AND NOT EXISTS (SELECT 1 FROM crawl_tasks WHERE crawl_job_id = {jobId} AND status = ANY ({PendingStatuses}))
            """, cancellationToken) == 1;

    /// <summary>
    /// One row per (site, URL). A newer fetch overwrites the crawl state; an older one (lost a race) changes
    /// nothing. 404/410 sets <c>removed_at</c> once; any other response clears it (the page came back).
    /// </summary>
    private async Task<Guid> UpsertPageAsync(CrawlTaskMessage message, FetchResult result, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var removedAt = result.StatusCode is 404 or 410 ? at : (DateTimeOffset?)null;
        var ids = await db.Database.SqlQuery<Guid>($"""
            INSERT INTO pages (id, site_id, url, first_seen_at, last_fetched_at, last_status_code, e_tag, last_modified, removed_at)
            VALUES ({Guid.CreateVersion7()}, {message.SiteId}, {message.Url}, {at}, {at}, {result.StatusCode}, {result.ETag}, {result.LastModified}, {removedAt})
            ON CONFLICT (site_id, url) DO UPDATE
            SET last_fetched_at = excluded.last_fetched_at,
                last_status_code = excluded.last_status_code,
                e_tag = COALESCE(excluded.e_tag, pages.e_tag),
                last_modified = COALESCE(excluded.last_modified, pages.last_modified),
                removed_at = CASE WHEN excluded.removed_at IS NULL THEN NULL ELSE COALESCE(pages.removed_at, excluded.removed_at) END
            WHERE pages.last_fetched_at IS NULL OR excluded.last_fetched_at >= pages.last_fetched_at
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);
        if (ids.Count == 1)
        {
            return ids[0];
        }
        return await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM pages WHERE site_id = {message.SiteId} AND url = {message.Url}
            """).ToListAsync(cancellationToken) is [var id] ? id : throw new InvalidOperationException("The page row disappeared.");
    }

    /// <summary>One observation per task: a redelivered message doesn't record the same fetch twice.</summary>
    private Task InsertFetchAsync(Guid pageId, TaskCompletion completion, FetchResult result, CancellationToken cancellationToken)
    {
        var headers = new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = JsonSerializer.Serialize(result.Headers) };
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO page_fetches (id, page_id, crawl_task_id, fetched_at, fetch_mode, status_code, headers, e_tag, last_modified, raw_html)
            VALUES ({Guid.CreateVersion7()}, {pageId}, {completion.Message.TaskId}, {completion.At}, {completion.FetchMode.ToString()},
                    {result.StatusCode}, {headers}, {result.ETag}, {result.LastModified}, {result.Body})
            ON CONFLICT (crawl_task_id) DO NOTHING
            """, cancellationToken);
    }

    /// <summary>One edge per (page, target) with the latest anchor text; links no longer present keep their row.</summary>
    private Task UpsertLinksAsync(Guid pageId, IReadOnlyList<DiscoveredLink> links, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var edges = links.GroupBy(l => l.Url.Value).Select(g => Link.Discover(pageId, g.First().Url, g.First().Text, at)).ToList();
        if (edges.Count == 0)
        {
            return Task.CompletedTask;
        }
        Guid[] ids = [.. edges.Select(e => e.Id)];
        string[] urls = [.. edges.Select(e => e.TargetUrl.Value)];
        string[] texts = [.. edges.Select(e => e.Text)];
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO links (id, source_page_id, target_url, text, first_seen_at, last_seen_at)
            SELECT id, {pageId}, url, text, {at}, {at} FROM unnest({ids}, {urls}, {texts}) AS l(id, url, text)
            ON CONFLICT (source_page_id, target_url) DO UPDATE
            SET text = excluded.text, last_seen_at = GREATEST(links.last_seen_at, excluded.last_seen_at)
            """, cancellationToken);
    }

    /// <summary>Child tasks are part of the parent's transaction: they act as its outbox (ADR 0012).</summary>
    private Task InsertChildrenAsync(CrawlTaskMessage parent, IReadOnlyList<ChildTask> children, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (children.Count == 0)
        {
            return Task.CompletedTask;
        }
        Guid[] ids = [.. children.Select(_ => Guid.CreateVersion7())];
        string[] urls = [.. children.Select(c => c.Url.Value)];
        int[] depths = [.. children.Select(c => c.Depth)];
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO crawl_tasks (id, crawl_job_id, url, depth, status, attempt_count, enqueued_at, discovered_by_task_id)
            SELECT id, {parent.JobId}, url, depth, {nameof(CrawlTaskStatus.Queued)}, 0, {at}, {parent.TaskId}
            FROM unnest({ids}, {urls}, {depths}) AS c(id, url, depth)
            ON CONFLICT (crawl_job_id, url) DO NOTHING
            """, cancellationToken);
    }

    /// <summary>Returns the id of a version this task created, if any (the caller publishes its index job after the commit).</summary>
    private async Task<Guid?> WriteContentAsync(Guid pageId, TaskCompletion completion, CancellationToken cancellationToken)
    {
        switch (completion.Content)
        {
            case TaskContent.Document document when completion.Outcome == TaskOutcome.Succeeded:
                return await WriteDocumentAsync(pageId, completion.Message.TaskId, document.Valid, cancellationToken);
            case TaskContent.Rejected rejected when completion.Outcome == TaskOutcome.Succeeded:
                await WriteRejectionAsync(pageId, completion, rejected, cancellationToken);
                return null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Document (one per page) → row lock → metrics (an observation of this task) → if this fetch is the newest: a version
    /// for this content hash (a new number only for new content; a revert reuses the old version), its blocks and its chunks
    /// (both chunkers, P16a), and the document points at it. Every insert is ON CONFLICT on a natural key, so a redelivered task changes nothing.
    /// Returns the new version's id, or null when no version was created (unchanged content, a revert, or an older fetch).
    /// </summary>
    private async Task<Guid?> WriteDocumentAsync(Guid pageId, Guid taskId, ValidDocument valid, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO documents (id, page_id, kind, first_seen_at)
            VALUES ({Guid.CreateVersion7()}, {pageId}, {valid.Kind.ToString()}, {valid.CapturedAt})
            ON CONFLICT (page_id) DO NOTHING
            """, cancellationToken);
        var document = (await db.Database.SqlQuery<DocumentRow>($"""
            SELECT id AS document_id, last_processed_at AS last_processed_at FROM documents WHERE page_id = {pageId} FOR UPDATE
            """).ToListAsync(cancellationToken)).Single(); // not composed: EF would wrap FOR UPDATE in a subquery

        if (valid.Metrics is { } metrics)
        {
            var snapshot = MetricsSnapshot.Capture(
                document.DocumentId, taskId, valid.CapturedAt, metrics.Likes, metrics.Views, metrics.Replies, metrics.Stars);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO metrics_snapshots (id, document_id, crawl_task_id, captured_at, likes, views, replies, stars)
                VALUES ({snapshot.Id}, {snapshot.DocumentId}, {snapshot.CrawlTaskId}, {snapshot.CapturedAt}, {snapshot.Likes},
                        {snapshot.Views}, {snapshot.Replies}, {snapshot.Stars})
                ON CONFLICT (crawl_task_id) DO NOTHING
                """, cancellationToken);
        }

        if (document.LastProcessedAt is { } last && valid.CapturedAt < last)
        {
            return null; // an older fetch lost the race: it must not move the current version back
        }

        var next = (await db.Database.SqlQuery<int>($"""
            SELECT COALESCE(MAX(version_number), 0) + 1 AS "Value" FROM document_versions WHERE document_id = {document.DocumentId}
            """).ToListAsync(cancellationToken)).Single();
        var version = DocumentVersion.Create(document.DocumentId, next, valid.Content, valid.CapturedAt, valid.Concepts);
        var siteFields = Jsonb(JsonSerializer.Serialize(version.SiteFields, SiteFieldsJsonConverter.Options));
        var inserted = await db.Database.SqlQuery<Guid>($"""
            INSERT INTO document_versions (id, document_id, version_number, content_hash, captured_at, title, published_at, site_fields, concepts)
            VALUES ({version.Id}, {version.DocumentId}, {version.VersionNumber}, {version.ContentHash.Value}, {version.CapturedAt},
                    {version.Title}, {version.PublishedAt}, {siteFields}, {TextArray(version.Concepts)})
            ON CONFLICT (document_id, content_hash) DO NOTHING
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);

        Guid versionId;
        if (inserted.Count == 1)
        {
            versionId = inserted[0];
            foreach (var block in version.Blocks)
            {
                await InsertBlockAsync(versionId, block, cancellationToken);
            }
            // Full-text search (ADR 0016): a version never changes, so its vector is computed exactly once, here, in the
            // same transaction as its blocks. A committed version therefore always has one.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE document_versions SET search_vector = document_search_vector(id) WHERE id = {versionId}
                """, cancellationToken);
            // Chunks (P16a): cut from the same blocks, in the same transaction, with no model call. Embedding them is a
            // separate job (ADR 0020), published by the caller after the commit.
            await ChunkWriter.InsertAsync(db, DocumentChunks.Create(version, valid.SiteId, valid.Url), cancellationToken);
        }
        else
        {
            // Unchanged content (or a revert to earlier content): the version with this hash already exists.
            versionId = (await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM document_versions WHERE document_id = {document.DocumentId} AND content_hash = {version.ContentHash.Value}
                """).ToListAsync(cancellationToken)).Single();
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE documents SET current_version_id = {versionId}, last_processed_at = {valid.CapturedAt} WHERE id = {document.DocumentId}
            """, cancellationToken);
        return inserted.Count == 1 ? versionId : null;
    }

    /// <summary>Blocks are written only together with a new version (ordinal is unique per version).</summary>
    private Task InsertBlockAsync(Guid versionId, Block block, CancellationToken cancellationToken) => block switch
    {
        TableBlock table => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO content_blocks (id, document_version_id, ordinal, block_type, caption, header, rows)
            VALUES ({table.Id}, {versionId}, {table.Ordinal}, 'table', {table.Caption},
                    {Jsonb(JsonSerializer.Serialize(table.Header, TableJson))}, {Jsonb(JsonSerializer.Serialize(table.Rows, TableJson))})
            ON CONFLICT (document_version_id, ordinal) DO NOTHING
            """, cancellationToken),
        ContentBlock content => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO content_blocks (id, document_version_id, ordinal, block_type, kind, text, heading_level, list_items, list_ordered, code_language)
            VALUES ({content.Id}, {versionId}, {content.Ordinal}, 'content', {content.Kind.ToString()}, {content.Text}, {content.HeadingLevel},
                    {TextArray(content.ListItems)}, {content.ListOrdered}, {content.CodeLanguage})
            ON CONFLICT (document_version_id, ordinal) DO NOTHING
            """, cancellationToken),
        _ => throw new InvalidOperationException($"Unknown block type {block.GetType().Name}."),
    };

    /// <summary>One rejection per task: the reasons (and the title, if any) are what the selector-breakage query counts.</summary>
    private Task WriteRejectionAsync(Guid pageId, TaskCompletion completion, TaskContent.Rejected rejected, CancellationToken cancellationToken)
    {
        var title = rejected.Title is { Length: > DocumentValidator.MaxTitleLength } longTitle ? longTitle[..DocumentValidator.MaxTitleLength] : rejected.Title;
        var rejection = DocumentRejection.Record(
            completion.Message.TaskId, pageId, completion.Message.SiteId, Domain.Urls.NormalizedUrl.Create(completion.Message.Url),
            rejected.Reasons, title, completion.At);
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO document_rejections (id, crawl_task_id, page_id, site_id, url, reasons, title, rejected_at)
            VALUES ({rejection.Id}, {rejection.CrawlTaskId}, {rejection.PageId}, {rejection.SiteId}, {rejection.Url.Value},
                    {rejection.Reasons.ToArray()}, {rejection.Title}, {rejection.RejectedAt})
            ON CONFLICT (crawl_task_id) DO NOTHING
            """, cancellationToken);
    }

    private static readonly JsonSerializerOptions TableJson = new(JsonSerializerDefaults.Web);

    private static NpgsqlParameter Jsonb(string json) => new() { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = json };

    private static NpgsqlParameter TextArray(IReadOnlyList<string>? items) =>
        new() { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text, Value = items is null ? DBNull.Value : items.ToArray() };

    private sealed record DocumentRow(Guid DocumentId, DateTimeOffset? LastProcessedAt);

    private sealed record ContextRow(string JobStatus, string Mode, string? ETag, DateTimeOffset? LastModified);

    private sealed record ChildRow(Guid TaskId, Guid JobId, string SiteId, string Url, int Depth);

    private sealed record ResetRow(Guid TaskId, string Status, Guid JobId, string JobStatus, string SiteId, string Url, int Depth);

    private sealed record IndexResetRow(Guid VersionId, DateTimeOffset? RetriedAt);
}
