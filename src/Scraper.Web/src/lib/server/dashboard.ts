import "server-only";
import type { AutoscalerStatus, CrawlProgress, CrawlSummary, DeadLetter, HealthResponse, SiteSummary } from "@/lib/api/types";
import type { Role, SessionData } from "@/lib/auth/session-data";
import { apiFor, ok, type ApiClient } from "./api";
import { serverEnv } from "./env";

export type HealthView = { readonly reachable: true; readonly health: HealthResponse } | { readonly reachable: false };

/** Everything the dashboard shows; the page renders it first, then /bff/dashboard serves the same shape every ~5 s. */
export interface DashboardData {
  /** When this was produced: relative times are computed against it, so server and browser agree. */
  readonly generatedAt: string;
  readonly health: HealthView;
  /** The most recent crawls, newest first. */
  readonly crawls: readonly CrawlSummary[];
  /** Every running crawl, for what the workers are on (a running crawl may be older than the recent ones). */
  readonly running: readonly CrawlSummary[];
  /** The newest crawl's progress and errors (running or the last one that finished). */
  readonly latest: CrawlProgress | null;
  /** The worker autoscaler; null when its status can't be read (the rest of the dashboard still loads). */
  readonly autoscaler: AutoscalerStatus | null;
  /** Admin controls' data; null for viewers. */
  readonly admin: { readonly sites: readonly SiteSummary[]; readonly deadLetters: readonly DeadLetter[]; readonly deadLetterTotal: number } | null;
}

export const RECENT_CRAWLS = 8;
export const DLQ_PREVIEW = 5;
export const RUNNING_CRAWLS = 50;

export interface DashboardDeps {
  readonly api: ApiClient;
  readonly fetchHealth: () => Promise<HealthView>;
  readonly role: Role;
  readonly now: Date;
}

export async function loadDashboard({ api, fetchHealth, role, now }: DashboardDeps): Promise<DashboardData> {
  const isAdmin = role === "admin";
  const [health, autoscaler, crawls, running, sites, dlq] = await Promise.all([
    fetchHealth(),
    api.GET("/autoscaler").then(ok).catch(() => null),
    api.GET("/crawls", { params: { query: { pageSize: RECENT_CRAWLS } } }).then(ok),
    api.GET("/crawls", { params: { query: { status: "Running", pageSize: RUNNING_CRAWLS } } }).then(ok),
    isAdmin ? api.GET("/sites").then(ok) : Promise.resolve(null),
    isAdmin ? api.GET("/dlq", { params: { query: { pageSize: DLQ_PREVIEW } } }).then(ok) : Promise.resolve(null),
  ]);
  const newest = crawls.items[0];
  const latest = newest ? ok(await api.GET("/crawls/{id}", { params: { path: { id: newest.id } } })) : null;
  return {
    generatedAt: now.toISOString(),
    health,
    autoscaler,
    crawls: crawls.items,
    running: running.items.filter((c) => c.status === "Running"),
    latest,
    admin: sites && dlq ? { sites, deadLetters: dlq.items, deadLetterTotal: dlq.total } : null,
  };
}

/**
 * /health answers 503 with a body when a dependency is down, which is exactly what the dashboard should show, so it is
 * read with a plain fetch instead of the typed client (whose middleware throws on any non-2xx).
 */
export async function fetchHealth(): Promise<HealthView> {
  try {
    const response = await fetch(`${serverEnv().API_BASE_URL}/health`, { cache: "no-store", signal: AbortSignal.timeout(4000) });
    if (response.status !== 200 && response.status !== 503) {
      return { reachable: false };
    }
    return { reachable: true, health: (await response.json()) as HealthResponse };
  } catch {
    return { reachable: false };
  }
}

export function getDashboard(session: SessionData): Promise<DashboardData> {
  return loadDashboard({ api: apiFor(session.accessToken), fetchHealth, role: session.role, now: new Date() });
}
