/**
 * "just now", "3 min ago", "2 h ago", "4 days ago", relative to a fixed `now`. The page passes the time its data was
 * produced, so the server render and the browser's first render print the same words (no hydration mismatch).
 */
export function relativeTime(iso: string, now: Date): string {
  const seconds = Math.round((now.getTime() - Date.parse(iso)) / 1000);
  if (Number.isNaN(seconds)) return "";
  if (seconds < 45) return "just now";
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return `${minutes} min ago`;
  const hours = Math.round(minutes / 60);
  if (hours < 24) return `${hours} h ago`;
  const days = Math.round(hours / 24);
  return `${days} ${days === 1 ? "day" : "days"} ago`;
}

// Swedish formatting is ISO-like (2026-12-02 10:41): the same everywhere, whatever the viewer's locale.
const ABSOLUTE = new Intl.DateTimeFormat("sv-SE", { timeZone: "UTC", year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });

/** 2026-12-02 10:41 UTC: unambiguous for tooltips and titles. */
export function absoluteTime(iso: string): string {
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? "" : `${ABSOLUTE.format(d)} UTC`;
}

export const formatCount = (n: number) => n.toLocaleString("en-US");
