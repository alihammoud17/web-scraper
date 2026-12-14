import type { TaskStatusCounts } from "@/lib/api/types";
import { formatCount } from "@/lib/format";
import { describeCounts, TASK_STATUSES, TONE_BG } from "@/lib/status";
import { cn } from "@/lib/utils";

// The bar fills from the left like any progress bar: finished tasks first, the work still waiting at the right end.
// (The stage cells below keep the order work moves in, TASK_STATUSES.)
const BAR_ORDER = ["succeeded", "skipped", "failed", "deadLettered", "inProgress", "queued"] as const;
const BAR_STATUSES = BAR_ORDER.map((key) => TASK_STATUSES.find((s) => s.key === key)!);

/** A crawl's tasks as one proportional strip, coloured by status. Screen readers get the counts as a sentence. */
export function TaskBar({ counts, className }: { readonly counts: TaskStatusCounts; readonly className?: string }) {
  return (
    <div role="img" aria-label={describeCounts(counts)} className={cn("flex h-2 w-full overflow-hidden rounded-sm bg-muted", className)}>
      {counts.total > 0 &&
        BAR_STATUSES.filter((s) => counts[s.key] > 0).map((s) => (
          <span key={s.key} className={cn("h-full", TONE_BG[s.tone])} style={{ width: `${(counts[s.key] / counts.total) * 100}%` }} />
        ))}
    </div>
  );
}

/**
 * The crawl as a Jenkins-style stage view: one cell per task status, in the order work moves, each with its count and
 * a coloured rule. Empty statuses stay visible but quiet, so the shape never jumps while numbers change.
 */
export function StageCells({ counts }: { readonly counts: TaskStatusCounts }) {
  return (
    <ol className="grid grid-cols-2 gap-px overflow-hidden rounded-md border bg-border sm:grid-cols-3 lg:grid-cols-6">
      {TASK_STATUSES.map((s) => {
        const n = counts[s.key];
        return (
          <li key={s.key} className="relative grid gap-0.5 bg-card px-3 pt-3 pb-2.5">
            <span aria-hidden className={cn("absolute inset-x-0 top-0 h-0.5", n > 0 ? TONE_BG[s.tone] : "bg-transparent")} />
            <span className="condensed text-sm text-muted-foreground">{s.label}</span>
            <span className={cn("text-xl font-semibold leading-tight", n === 0 && "text-muted-foreground/60")}>{formatCount(n)}</span>
          </li>
        );
      })}
    </ol>
  );
}
