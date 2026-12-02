import type { TaskStatusCounts } from "@/lib/api/types";

/** A crawl's task statuses in the order work moves through them, with the colour token each one uses. */
export const TASK_STATUSES = [
  { key: "queued", label: "Queued", tone: "queued" },
  { key: "inProgress", label: "In progress", tone: "running" },
  { key: "succeeded", label: "Succeeded", tone: "succeeded" },
  { key: "skipped", label: "Skipped", tone: "skipped" },
  { key: "failed", label: "Failed, retrying", tone: "failed" },
  { key: "deadLettered", label: "Dead-lettered", tone: "dead" },
] as const satisfies readonly { key: Exclude<keyof TaskStatusCounts, "total">; label: string; tone: Tone }[];

export type Tone = "queued" | "running" | "succeeded" | "skipped" | "failed" | "dead";

/** Tailwind classes per tone. Spelled out in full so Tailwind's scanner sees them. */
export const TONE_BG: Record<Tone, string> = {
  queued: "bg-status-queued/35",
  running: "bg-status-running",
  succeeded: "bg-status-succeeded",
  skipped: "bg-status-skipped/70",
  failed: "bg-status-failed",
  dead: "bg-status-dead",
};

export const TONE_TEXT: Record<Tone, string> = {
  queued: "text-status-queued",
  running: "text-status-running",
  succeeded: "text-status-succeeded",
  skipped: "text-status-skipped",
  failed: "text-status-failed",
  dead: "text-status-dead",
};

/** A crawl job's status (Pending, Running, Completed, Failed, Cancelled) as a tone. */
export function jobTone(status: string): Tone {
  switch (status) {
    case "Running":
      return "running";
    case "Completed":
      return "succeeded";
    case "Failed":
      return "failed";
    case "Cancelled":
      return "skipped";
    default:
      return "queued";
  }
}

/** "7 tasks: 2 queued, 1 in progress, …" for screen readers; zero counts are left out. */
export function describeCounts(counts: TaskStatusCounts): string {
  if (counts.total === 0) {
    return "No tasks yet";
  }
  const parts = TASK_STATUSES.filter((s) => counts[s.key] > 0).map((s) => `${counts[s.key]} ${s.label.toLowerCase()}`);
  return `${counts.total} ${counts.total === 1 ? "task" : "tasks"}: ${parts.join(", ")}`;
}

export const isActiveJob = (status: string) => status === "Running" || status === "Pending";
