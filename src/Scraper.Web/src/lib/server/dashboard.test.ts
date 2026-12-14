import { describe, expect, it } from "vitest";
import { createApiClient } from "./api";
import { loadDashboard, type HealthView } from "./dashboard";

const counts = { queued: 1, inProgress: 0, succeeded: 2, failed: 0, deadLettered: 0, skipped: 0, total: 3 };
const crawl = (id: string, status: string) => ({
  id, siteId: "testsite", mode: "Full", status, requestedAt: "2026-12-02T10:00:00Z", startedAt: "2026-12-02T10:00:00Z", finishedAt: null, tasks: counts,
});

const autoscaler = {
  state: "running", minWorkers: 2, maxWorkers: 4, messagesPerWorker: 20, currentWorkers: 2, targetWorkers: 2, queueLength: 4,
  updatedAt: "2026-12-02T10:04:58Z", recentDecisions: [],
};

/** A fake API that answers by path and records what was asked. */
function fakeApi(overrides: Record<string, unknown> = {}) {
  const asked: string[] = [];
  const routes: Record<string, unknown> = {
    "/crawls": { items: [crawl("c2", "Running"), crawl("c1", "Completed")], page: 1, pageSize: 8, total: 2 },
    "/crawls/c2": { ...crawl("c2", "Running"), errorCount: 0, errors: [] },
    "/sites": [{ id: "testsite", name: "Test site", baseUrl: "http://testsite:8080/", fetchMode: "Http", requestsPerSecond: 5, maxDepth: 3, maxPages: 100 }],
    "/dlq": { items: [], page: 1, pageSize: 5, total: 0 },
    "/autoscaler": autoscaler,
    ...overrides,
  };
  const fetchFn = async (input: RequestInfo | URL) => {
    const url = new URL(input instanceof Request ? input.url : String(input));
    asked.push(url.pathname + url.search);
    const body = routes[url.pathname];
    return body === undefined ? new Response("{}", { status: 404 }) : new Response(JSON.stringify(body), { headers: { "content-type": "application/json" } });
  };
  return { asked, api: createApiClient({ baseUrl: "http://api:8080", accessToken: "t", fetch: fetchFn as typeof fetch }) };
}

const healthy: HealthView = { reachable: true, health: { status: "healthy", postgres: "healthy", redis: "healthy", rabbitmq: "healthy", activeWorkers: 2, queueLength: 4 } };
const now = new Date("2026-12-02T10:05:00Z");

describe("loadDashboard", () => {
  it("gives a viewer health, recent crawls and the newest crawl's progress, without admin data", async () => {
    const { api, asked } = fakeApi();

    const data = await loadDashboard({ api, fetchHealth: async () => healthy, role: "viewer", now });

    expect(data.generatedAt).toBe("2026-12-02T10:05:00.000Z");
    expect(data.crawls.map((c) => c.id)).toEqual(["c2", "c1"]);
    expect(data.latest?.id).toBe("c2");
    // Every running crawl, asked for on its own: one older than the recent ones still has workers on it.
    expect(asked).toContain("/crawls?status=Running&pageSize=50");
    expect(data.running.map((c) => c.id)).toEqual(["c2"]);
    expect(data.autoscaler).toEqual(autoscaler);
    expect(data.admin).toBeNull();
    expect(asked).not.toContain("/sites");
    expect(asked.some((a) => a.startsWith("/dlq"))).toBe(false);
  });

  it("adds the sites and the dead-letter preview for an admin", async () => {
    const { api } = fakeApi();

    const data = await loadDashboard({ api, fetchHealth: async () => healthy, role: "admin", now });

    expect(data.admin?.sites.map((s) => s.id)).toEqual(["testsite"]);
    expect(data.admin?.deadLetterTotal).toBe(0);
  });

  it("still loads when the autoscaler's status can't be read", async () => {
    const { api } = fakeApi({ "/autoscaler": undefined });

    const data = await loadDashboard({ api, fetchHealth: async () => healthy, role: "viewer", now });

    expect(data.autoscaler).toBeNull();
    expect(data.crawls).toHaveLength(2);
  });

  it("still loads when the health check can't reach the API", async () => {
    const { api } = fakeApi();

    const data = await loadDashboard({ api, fetchHealth: async () => ({ reachable: false }), role: "viewer", now });

    expect(data.health).toEqual({ reachable: false });
  });
});
