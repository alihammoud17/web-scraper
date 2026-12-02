import { jobTone, TONE_BG } from "@/lib/status";
import { cn } from "@/lib/utils";

/** A crawl's status: a coloured dot plus the word (never colour alone). A running crawl's dot pulses gently. */
export function JobStatus({ status }: { readonly status: string }) {
  const tone = jobTone(status);
  return (
    <span className="condensed inline-flex items-center gap-1.5 text-sm font-medium whitespace-nowrap">
      <span
        aria-hidden
        className={cn("size-2 rounded-full", TONE_BG[tone], tone === "queued" && "border border-status-queued bg-transparent", status === "Running" && "motion-safe:animate-pulse")}
      />
      {status}
    </span>
  );
}
