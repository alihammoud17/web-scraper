import { bffJson } from "@/lib/server/bff";
import { getDashboard } from "@/lib/server/dashboard";

/** Polled by the dashboard about every 5 s (only while the tab is visible): the same data as its first render. */
export function GET() {
  return bffJson(getDashboard);
}
