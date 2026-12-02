import { absoluteTime } from "@/lib/format";

/** The page answered 404/410 on a later crawl: the document is kept, marked removed (never deleted). */
export function RemovedBadge({ removedAt }: { readonly removedAt: string }) {
  return (
    <span
      className="condensed inline-flex items-center gap-1 rounded-sm border border-status-failed/40 bg-status-failed/10 px-1.5 py-px text-xs font-medium text-status-failed"
      title={`Removed from the site: ${absoluteTime(removedAt)}`}
    >
      Removed
    </span>
  );
}
