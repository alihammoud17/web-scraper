"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Ago } from "@/components/common/ago";
import { JobStatus } from "@/components/common/job-status";
import { fetchBff } from "@/components/query-provider";
import type { CrawlView } from "@/lib/server/crawls";
import { isActiveJob } from "@/lib/status";
import { workersNow } from "@/lib/workers";
import { CancelCrawlButton } from "./cancel-crawl-button";
import { ErrorTable } from "./error-table";
import { StageCells, TaskBar } from "./task-bar";

/** One crawl, live: polls every 5 s while it is pending or running and the tab is visible; stops once it finished. */
export function CrawlLive({ initial }: { readonly initial: CrawlView }) {
  const queryClient = useQueryClient();
  const key = ["crawl", initial.crawl.id];
  const { data } = useQuery({
    queryKey: key,
    queryFn: () => fetchBff<CrawlView>(`/bff/crawls/${initial.crawl.id}`),
    initialData: initial,
    refetchInterval: (query) => (query.state.data && isActiveJob(query.state.data.crawl.status) ? 5_000 : false),
    refetchIntervalInBackground: false,
  });
  const { crawl, generatedAt: now, activeWorkers } = data;
  return (
    <div className="grid gap-6">
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-md border bg-card px-4 py-3" data-guide="crawl-status">
        <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm">
          <JobStatus status={crawl.status} />
          <span className="text-muted-foreground">{crawl.mode} crawl</span>
          {crawl.status === "Running" && <span className="font-medium" data-testid="workers-now">{workersNow(crawl.tasks.inProgress, activeWorkers)}</span>}
          <span className="text-muted-foreground">requested <Ago iso={crawl.requestedAt} now={now} /></span>
          {crawl.finishedAt && <span className="text-muted-foreground">finished <Ago iso={crawl.finishedAt} now={now} /></span>}
          <span className="font-mono text-xs text-muted-foreground">{crawl.id}</span>
        </div>
        {isActiveJob(crawl.status) && (
          <CancelCrawlButton id={crawl.id} siteId={crawl.siteId} onDone={() => void queryClient.invalidateQueries({ queryKey: key })} />
        )}
      </div>
      <div className="grid gap-3" data-guide="crawl-progress">
        <TaskBar counts={crawl.tasks} className="h-2.5" />
        <StageCells counts={crawl.tasks} />
      </div>
      <section className="grid gap-3" aria-labelledby="crawl-errors" data-guide="crawl-errors">
        <h2 id="crawl-errors" className="text-lg font-semibold">Errors</h2>
        {crawl.errorCount === 0 ? (
          <p className="text-muted-foreground">No task is failing or dead-lettered in this crawl.</p>
        ) : (
          <>
            <p className="text-sm text-muted-foreground">
              {crawl.errorCount} {crawl.errorCount === 1 ? "task" : "tasks"}; the newest {crawl.errors.length} are listed.
            </p>
            <ErrorTable errors={crawl.errors} now={now} caption="Failing and dead-lettered tasks of this crawl" />
          </>
        )}
      </section>
    </div>
  );
}
