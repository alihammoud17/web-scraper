import "server-only";
import type { CrawlProgress } from "@/lib/api/types";
import type { SessionData } from "@/lib/auth/session-data";
import { apiFor, ok } from "./api";
import { fetchHealth } from "./dashboard";

export interface CrawlView {
  readonly generatedAt: string;
  readonly crawl: CrawlProgress;
  /** The workers alive now (heartbeats), for "3 of 4 workers on it now"; null when the health check failed. */
  readonly activeWorkers: number | null;
}

/** One crawl's progress for /crawls/[id] and its polling route. */
export async function getCrawl(session: SessionData, id: string): Promise<CrawlView> {
  const [crawl, health] = await Promise.all([apiFor(session.accessToken).GET("/crawls/{id}", { params: { path: { id } } }).then(ok), fetchHealth()]);
  return { generatedAt: new Date().toISOString(), crawl, activeWorkers: health.reachable ? health.health.activeWorkers : null };
}

export const isUuid = (value: string) => /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value);
