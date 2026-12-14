import type { CrawlSummary } from "@/lib/api/types";

/**
 * What the workers are doing, by crawl. Workers aren't assigned to crawls: they all read one shared queue, and each
 * holds one crawl task at a time (prefetch 1). So a running crawl's in-progress tasks are the workers on it right now
 * (a worker waiting for the site's rate-limit token included). The rest are on no crawl task: idle, or answering an
 * index or query job.
 */
export interface WorkerBreakdown {
  readonly crawls: readonly { readonly id: string; readonly siteId: string; readonly workers: number }[];
  readonly notOnCrawl: number;
}

export function workerBreakdown(running: readonly CrawlSummary[], activeWorkers: number): WorkerBreakdown {
  const crawls = running.filter((c) => c.status === "Running" && c.tasks.inProgress > 0).map((c) => ({ id: c.id, siteId: c.siteId, workers: c.tasks.inProgress }));
  const onCrawls = crawls.reduce((sum, c) => sum + c.workers, 0);
  return { crawls, notOnCrawl: Math.max(0, activeWorkers - onCrawls) };
}

/** "3 of 4 workers on it now"; without the active count (the health check failed), "3 workers on it now". */
export function workersNow(inProgress: number, activeWorkers: number | null): string {
  const of = activeWorkers === null ? "" : ` of ${activeWorkers}`;
  return `${inProgress}${of} ${activeWorkers === null && inProgress === 1 ? "worker" : "workers"} on it now`;
}
