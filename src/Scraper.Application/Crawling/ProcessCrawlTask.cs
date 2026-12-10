using Scraper.Application.Ai;
using Scraper.Application.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Application.Crawling;

/// <summary>
/// Processes one task message and tells the consumer what to do with it. The rule that makes crashes safe:
/// <see cref="TaskDisposition.Ack"/> is returned only after the database transaction has committed and the
/// task's children have been published (confirmed). Anything earlier is lost with the worker and redone
/// on redelivery; the database writes are idempotent, so redoing them changes nothing. Content processing (extract,
/// validate, hash) happens in memory before that commit, so a page's document is committed with its fetch (ADR 0013).
/// A new version's embedding job is published after the commit too (ADR 0020): the version row is its outbox.
/// </summary>
public sealed class ProcessCrawlTask(
    ICrawlStore store,
    ISiteCatalog sites,
    PoliteFetcher fetcher,
    ILinkExtractor links,
    IEnumerable<IContentExtractor> extractors,
    IDocumentValidator validator,
    ISeenUrlStore seen,
    ICrawlBudget budget,
    ITaskQueue queue,
    IIndexQueue index,
    RetryPolicy policy,
    IFailureClassifier failures,
    TimeProvider time)
{
    private readonly Dictionary<string, IContentExtractor> _extractors = extractors.ToDictionary(e => e.SiteId);

    public async Task<TaskDisposition> HandleAsync(CrawlTaskMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!await store.TryStartTaskAsync(message.TaskId, cancellationToken))
        {
            // Duplicate delivery of a finished task. If the previous holder crashed after its commit but
            // before publishing, its children are still queued: publish them again (the outbox rule). The same goes for
            // the index job of the page's version; a redundant one costs nothing (every chunk is a cache hit).
            await queue.PublishAsync(await store.GetQueuedChildrenAsync(message.TaskId, cancellationToken), cancellationToken);
            if (await store.GetPageVersionAsync(message.TaskId, cancellationToken) is { } versionId)
            {
                await index.PublishAsync([new IndexJobMessage(versionId, Attempt: 1)], cancellationToken);
            }
            return TaskDisposition.Ack;
        }

        try
        {
            return await ProcessAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            var kind = failures.Classify(exception);
            if (kind == FailureKind.Unknown)
            {
                throw; // a bug: the consumer rejects the message and the broker dead-letters it
            }
            return await ToDispositionAsync(message, policy.DecideFailure(Describe(exception), kind == FailureKind.Transient, message.Attempt), cancellationToken);
        }
    }

    private async Task<TaskDisposition> ProcessAsync(CrawlTaskMessage message, CancellationToken cancellationToken)
    {
        var context = await store.GetTaskContextAsync(message.TaskId, cancellationToken);
        var site = await sites.FindByIdAsync(message.SiteId, cancellationToken);
        if (context.JobStatus is CrawlJobStatus.Cancelled or CrawlJobStatus.Failed || site is null)
        {
            return await CompleteAsync(message, TaskOutcome.Skipped, null, site, [], [], site is null ? "site no longer configured" : "job stopped", cancellationToken);
        }

        var url = NormalizedUrl.Create(message.Url);
        var request = context.Mode == CrawlMode.Incremental
            ? new FetchRequest(url, context.ETag, context.LastModified)
            : new FetchRequest(url);
        var outcome = await fetcher.FetchAsync(request, cancellationToken);
        var fetchedAt = time.GetUtcNow();

        var decision = policy.Decide(outcome, message.Attempt);
        switch (decision)
        {
            case TaskDecision.Succeed succeed:
                var found = outcome.Kind == PoliteFetchKind.Fetched ? ExtractLinks(outcome.Result!, url) : [];
                var children = await ChooseChildrenAsync(message, site, outcome, found, cancellationToken);
                var content = !succeed.PageRemoved && outcome.Kind == PoliteFetchKind.Fetched
                    ? ProcessContent(site, url, outcome.Result!, fetchedAt)
                    : new TaskContent.None();
                return await CompleteAsync(
                    message, succeed.PageRemoved ? TaskOutcome.PageRemoved : TaskOutcome.Succeeded, outcome.Result, site, found, children, null,
                    cancellationToken, fetchedAt, content);
            case TaskDecision.Skip skip:
                return await CompleteAsync(message, TaskOutcome.Skipped, null, site, [], [], skip.Reason, cancellationToken);
            default:
                return await ToDispositionAsync(message, decision, cancellationToken);
        }
    }

    private async Task<TaskDisposition> CompleteAsync(
        CrawlTaskMessage message, TaskOutcome outcome, FetchResult? result, SiteConfig? site,
        IReadOnlyList<DiscoveredLink> found, IReadOnlyList<ChildTask> children, string? skipReason, CancellationToken cancellationToken,
        DateTimeOffset? at = null, TaskContent? content = null)
    {
        var completion = new TaskCompletion(
            message, outcome, result, site?.FetchMode ?? FetchMode.Http, found, children, skipReason, at ?? time.GetUtcNow(), content);

        // 1. Commit (one transaction). 2. Mark seen, publish children and the new version's index job. 3. Only then ack.
        var committed = await store.CompleteTaskAsync(completion, cancellationToken);
        await seen.MarkSeenAsync(message.JobId, [.. children.Select(c => c.Url)], cancellationToken);
        await queue.PublishAsync(committed.Children, cancellationToken);
        if (committed.NewVersionId is { } versionId)
        {
            await index.PublishAsync([new IndexJobMessage(versionId, Attempt: 1)], cancellationToken);
        }
        await store.TryCompleteJobAsync(message.JobId, cancellationToken);
        return TaskDisposition.Ack;
    }

    private IReadOnlyList<DiscoveredLink> ExtractLinks(FetchResult result, NormalizedUrl url) =>
        IsHtml(result) && result.Body is { Length: > 0 } body ? links.Extract(body, url) : [];

    /// <summary>
    /// Extract → validate → hash, in memory. A 2xx HTML body of a site with an extractor gives a document or a rejection;
    /// anything else gives none. An extractor exception becomes a rejection: a parser bug must not dead-letter a good fetch.
    /// </summary>
    private TaskContent ProcessContent(SiteConfig site, NormalizedUrl url, FetchResult result, DateTimeOffset fetchedAt)
    {
        if (!result.IsSuccess || !IsHtml(result) || result.Body is not { Length: > 0 } body || !_extractors.TryGetValue(site.Id, out var extractor))
        {
            return new TaskContent.None();
        }

        ExtractionResult extraction;
        try
        {
            extraction = extractor.Extract(body, url);
        }
#pragma warning disable CA1031 // Any extractor failure is recorded as a rejection instead of failing the task.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return new TaskContent.Rejected([$"extractor error: {exception.GetType().Name}: {exception.Message}"], null);
        }

        switch (extraction)
        {
            case ExtractionResult.Extracted extracted:
                var candidate = extracted.Candidate with { CapturedAt = fetchedAt };
                return validator.Validate(candidate) switch
                {
                    ValidationResult.Valid valid => new TaskContent.Document(valid.Document),
                    ValidationResult.Invalid invalid => new TaskContent.Rejected(invalid.Reasons, candidate.Title),
                    _ => throw new InvalidOperationException("Unexpected validation result."),
                };
            case ExtractionResult.Failed failed:
                return new TaskContent.Rejected([failed.Reason], null);
            default:
                return new TaskContent.None();
        }
    }

    private static bool IsHtml(FetchResult result) =>
        !result.Headers.TryGetValue("content-type", out var type) || type.Contains("html", StringComparison.OrdinalIgnoreCase);

    /// <summary>In scope, within the depth limit, not seen in this job, and within the page budget.</summary>
    private async Task<IReadOnlyList<ChildTask>> ChooseChildrenAsync(
        CrawlTaskMessage message, SiteConfig site, PoliteFetchOutcome outcome, IReadOnlyList<DiscoveredLink> found, CancellationToken cancellationToken)
    {
        // A redirect target replaces the page at the same depth. Links go one level deeper, except listing page → listing
        // page, which stays at the same depth (SiteConfig.ChildDepth, pagination-aware).
        var parent = NormalizedUrl.Create(message.Url);
        var depths = new Dictionary<NormalizedUrl, int>();
        var order = new List<NormalizedUrl>(); // discovery order decides who gets the remaining budget
        if (outcome.Kind == PoliteFetchKind.Redirected && outcome.RedirectTarget is { } target)
        {
            depths[target] = message.Depth;
            order.Add(target);
        }
        else
        {
            foreach (var link in found)
            {
                // The depth depends only on the parent and the link, so a repeated link gets the same depth.
                if (site.ChildDepth(parent, message.Depth, link.Url) is { } depth && depths.TryAdd(link.Url, depth))
                {
                    order.Add(link.Url);
                }
            }
        }

        var inScope = order.Where(site.IsInScope).ToList();
        if (inScope.Count == 0)
        {
            return [];
        }
        var unseen = await seen.FilterUnseenAsync(message.JobId, inScope, cancellationToken);
        var allowed = unseen.Count == 0 ? 0 : await budget.TryReserveAsync(message.JobId, site.MaxPages, unseen.Count, cancellationToken);
        return [.. unseen.Take(allowed).Select(u => new ChildTask(u, depths[u]))];
    }

    private async Task<TaskDisposition> ToDispositionAsync(CrawlTaskMessage message, TaskDecision decision, CancellationToken cancellationToken)
    {
        switch (decision)
        {
            case TaskDecision.Retry retry:
                await TryRecordRetryAsync(message, retry.Error, cancellationToken);
                return new TaskDisposition.Retry(retry.Delay, retry.Error);
            case TaskDecision.DeadLetter deadLetter:
                return new TaskDisposition.DeadLetter(deadLetter.Reason); // the dead-letter recorder writes the entry
            default:
                throw new InvalidOperationException($"Unexpected decision {decision}.");
        }
    }

    // Best effort: when the database itself is down, the retry still goes through the queue.
    private async Task TryRecordRetryAsync(CrawlTaskMessage message, string error, CancellationToken cancellationToken)
    {
        try
        {
            await store.RecordRetryAsync(message.TaskId, error, cancellationToken);
        }
        catch (Exception exception) when (failures.Classify(exception) == FailureKind.Transient)
        {
        }
    }

    private static string Describe(Exception exception) => exception switch
    {
        TimeoutException or OperationCanceledException => "timeout",
        _ => $"{exception.GetType().Name}: {exception.Message}",
    };
}
