import "server-only";
import type { CrawlProgress } from "@/lib/api/types";
import type { SessionData } from "@/lib/auth/session-data";
import { apiFor, ok } from "./api";

export interface CrawlView {
  readonly generatedAt: string;
  readonly crawl: CrawlProgress;
}

/** One crawl's progress for /crawls/[id] and its polling route. */
export async function getCrawl(session: SessionData, id: string): Promise<CrawlView> {
  const crawl = ok(await apiFor(session.accessToken).GET("/crawls/{id}", { params: { path: { id } } }));
  return { generatedAt: new Date().toISOString(), crawl };
}

export const isUuid = (value: string) => /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value);
