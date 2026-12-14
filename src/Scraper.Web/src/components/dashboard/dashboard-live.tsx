"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useCallback } from "react";
import { startCrawl } from "@/app/(console)/actions";
import { Ago } from "@/components/common/ago";
import { JobStatus } from "@/components/common/job-status";
import { fetchBff } from "@/components/query-provider";
import { CrawlTable } from "@/components/crawls/crawl-table";
import { ErrorTable } from "@/components/crawls/error-table";
import { StageCells, TaskBar } from "@/components/crawls/task-bar";
import type { DashboardData } from "@/lib/server/dashboard";
import { workerBreakdown, workersNow } from "@/lib/workers";
import { AutoscalerPanel } from "./autoscaler-panel";
import { DeadLetterTable } from "./dead-letter-table";
import { HealthStrip } from "./health-strip";
import { StartCrawlForm } from "./start-crawl-form";

export const POLL_MS = 5_000;

function Panel({ title, description, children, action, guide }: { title: string; description?: string | undefined; children: React.ReactNode; action?: React.ReactNode | undefined; guide?: string }) {
  return (
    <section className="grid gap-3" data-guide={guide} aria-labelledby={title.replace(/\W+/g, "-").toLowerCase()}>
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <div className="grid gap-0.5">
          <h2 id={title.replace(/\W+/g, "-").toLowerCase()} className="text-lg font-semibold">{title}</h2>
          {description && <p className="text-sm text-muted-foreground">{description}</p>}
        </div>
        {action}
      </div>
      {children}
    </section>
  );
}

/**
 * The dashboard after its server-rendered first load: TanStack Query refetches /bff/dashboard every 5 s while the tab
 * is visible (refetchIntervalInBackground stays false, so a hidden tab costs nothing), and after an admin action.
 */
export function DashboardLive({ initialData, isAdmin }: { readonly initialData: DashboardData; readonly isAdmin: boolean }) {
  const queryClient = useQueryClient();
  const { data, isError, dataUpdatedAt } = useQuery({
    queryKey: ["dashboard"],
    queryFn: () => fetchBff<DashboardData>("/bff/dashboard"),
    initialData,
    refetchInterval: POLL_MS,
    refetchIntervalInBackground: false,
  });
  const refresh = useCallback(() => void queryClient.invalidateQueries({ queryKey: ["dashboard"] }), [queryClient]);
  const latest = data.latest;
  const activeWorkers = data.health.reachable ? data.health.health.activeWorkers : null;
  const now = data.generatedAt;

  return (
    <div className="grid gap-8">
      <div className="grid gap-2" data-guide="dashboard-health">
        <HealthStrip view={data.health} />
        <p className="text-xs text-muted-foreground" aria-live="off">
          {isError ? "Refresh failed; showing the last data. Retrying." : <>Updated <Ago iso={new Date(dataUpdatedAt).toISOString()} now={new Date(dataUpdatedAt).toISOString()} />, every 5 s while this tab is open.</>}
        </p>
      </div>

      {data.autoscaler && (
        <Panel guide="dashboard-autoscaler" title="Autoscaling" description="Workers are shared by all running crawls; their number follows the tasks waiting across all of them, within the limits.">
          <AutoscalerPanel status={data.autoscaler} now={now} workers={activeWorkers === null ? null : workerBreakdown(data.running, activeWorkers)} />
        </Panel>
      )}

      <Panel
        guide="dashboard-latest"
        title={latest && latest.status === "Running" ? "Running crawl" : "Latest crawl"}
        description={latest ? undefined : "No crawl has run yet."}
        action={latest && isAdmin ? <Link href={`/crawls/${latest.id}` as never} className="text-sm text-primary underline-offset-2 hover:underline">Open crawl</Link> : undefined}
      >
        {latest && (
          <div className="grid gap-3">
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm">
              <span className="condensed text-base font-semibold">{latest.siteId}</span>
              <JobStatus status={latest.status} />
              <span className="text-muted-foreground">{latest.mode} crawl, started <Ago iso={latest.startedAt ?? latest.requestedAt} now={now} /></span>
              {latest.status === "Running" && <span className="font-medium">{workersNow(latest.tasks.inProgress, activeWorkers)}</span>}
              {latest.finishedAt && <span className="text-muted-foreground">finished <Ago iso={latest.finishedAt} now={now} /></span>}
            </div>
            <TaskBar counts={latest.tasks} className="h-2.5" />
            <StageCells counts={latest.tasks} />
            <div aria-live="polite" className="sr-only">{latest.status === "Running" ? `${latest.tasks.succeeded} of ${latest.tasks.total} tasks done` : ""}</div>
          </div>
        )}
      </Panel>

      {latest && latest.errorCount > 0 && (
        <Panel
          title="Recent errors"
          description={`${latest.errorCount} ${latest.errorCount === 1 ? "task is" : "tasks are"} failing or dead-lettered in this crawl${latest.errorCount > 10 ? "; the newest 10 are shown" : ""}.`}
        >
          <ErrorTable errors={latest.errors.slice(0, 10)} now={now} caption="Recent errors of the latest crawl" />
        </Panel>
      )}

      {data.crawls.length > 0 && (
        <Panel title="Recent crawls" action={isAdmin ? <Link href="/crawls" className="text-sm text-primary underline-offset-2 hover:underline">All crawls</Link> : undefined}>
          <CrawlTable crawls={data.crawls} now={now} caption="Recent crawls, newest first" linkToDetail={isAdmin} />
        </Panel>
      )}

      {isAdmin && data.admin && (
        <div className="grid gap-8 xl:grid-cols-2">
          <Panel guide="dashboard-start" title="Start a crawl" description="Crawls run on every worker, within each site's request rate.">
            <div className="rounded-md border bg-card p-4">
              <StartCrawlForm sites={data.admin.sites} action={startCrawl} onStarted={refresh} />
            </div>
          </Panel>
          <Panel
            guide="dashboard-dead-letters"
            title="Dead letters"
            description={data.admin.deadLetterTotal === 0 ? "None: every page either succeeded or is still being retried." : `${data.admin.deadLetterTotal} waiting for a retry.`}
            action={data.admin.deadLetterTotal > 0 ? <Link href="/dlq" className="text-sm text-primary underline-offset-2 hover:underline">All dead letters</Link> : undefined}
          >
            {data.admin.deadLetters.length > 0 && <DeadLetterTable items={data.admin.deadLetters} now={now} onChanged={refresh} caption="Newest dead letters" />}
          </Panel>
        </div>
      )}
    </div>
  );
}
