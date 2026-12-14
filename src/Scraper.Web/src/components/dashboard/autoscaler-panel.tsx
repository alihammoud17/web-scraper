import { Ago } from "@/components/common/ago";
import type { AutoscalerStatus } from "@/lib/api/types";
import { formatCount } from "@/lib/format";
import type { WorkerBreakdown } from "@/lib/workers";

const DECISIONS_SHOWN = 5;

/**
 * The worker autoscaler (P14): how many workers run and how many it wants, its limits, and its last decisions. When it
 * is stopped (no report for 30 s) the worker count is whatever compose last set, so the panel says so.
 */
export function AutoscalerPanel({ status, now, workers }: { readonly status: AutoscalerStatus; readonly now: string; readonly workers?: WorkerBreakdown | null }) {
  const decisions = status.recentDecisions.slice(0, DECISIONS_SHOWN);
  return (
    <div className="grid gap-3 rounded-md border bg-card p-4 text-sm">
      {status.state === "running" ? (
        <p className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="text-base font-semibold" data-testid="autoscaler-workers">
            Workers {status.currentWorkers}
            {status.targetWorkers !== status.currentWorkers && <> → {status.targetWorkers}</>}
          </span>
          <span className="text-muted-foreground">
            (min {status.minWorkers}, max {status.maxWorkers}; {status.messagesPerWorker} waiting tasks per worker
            {status.queueLength !== null && <>, {formatCount(status.queueLength)} waiting now</>})
          </span>
        </p>
      ) : (
        <p role="status" className="font-medium">Autoscaler stopped; worker count is fixed.</p>
      )}
      {workers && (
        <p data-testid="autoscaler-breakdown">
          <span className="text-muted-foreground">Now: </span>
          {workers.crawls.map((c) => (
            <span key={c.id}><span className="condensed font-medium">{c.siteId}</span> {c.workers} · </span>
          ))}
          <span className="text-muted-foreground">idle or other jobs</span> {workers.notOnCrawl}
        </p>
      )}
      {decisions.length === 0 ? (
        <p className="text-muted-foreground">No scaling changes yet.</p>
      ) : (
        <ol className="grid gap-1" aria-label="Recent scaling decisions, newest first">
          {decisions.map((d) => (
            <li key={`${d.at}-${d.from}-${d.to}`} className="flex flex-wrap gap-x-2">
              <span className="w-20 shrink-0 text-muted-foreground"><Ago iso={d.at} now={now} /></span>
              <span className="font-medium tabular-nums">{d.from} → {d.to}</span>
              <span className="text-muted-foreground">{d.reason}</span>
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}
