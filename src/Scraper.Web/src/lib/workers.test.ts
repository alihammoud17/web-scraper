import { describe, expect, it } from "vitest";
import type { CrawlSummary } from "@/lib/api/types";
import { workerBreakdown, workersNow } from "./workers";

const crawl = (id: string, siteId: string, status: string, inProgress: number): CrawlSummary => ({
  id, siteId, mode: "Full", status, requestedAt: "2026-12-15T10:00:00Z", startedAt: "2026-12-15T10:00:00Z", finishedAt: null,
  tasks: { queued: 5, inProgress, succeeded: 1, failed: 0, deadLettered: 0, skipped: 0, total: 6 + inProgress },
});

describe("workerBreakdown", () => {
  it("counts each running crawl's in-progress tasks as its workers, and the rest as not on a crawl", () => {
    const b = workerBreakdown([crawl("a", "jenkins-io", "Running", 2), crawl("b", "artifacthub", "Running", 1)], 4);

    expect(b.crawls).toEqual([{ id: "a", siteId: "jenkins-io", workers: 2 }, { id: "b", siteId: "artifacthub", workers: 1 }]);
    expect(b.notOnCrawl).toBe(1);
  });

  it("leaves out crawls with no worker on them and crawls that aren't running", () => {
    const b = workerBreakdown([crawl("a", "jenkins-io", "Running", 0), crawl("b", "artifacthub", "Completed", 1)], 2);

    expect(b.crawls).toEqual([]);
    expect(b.notOnCrawl).toBe(2);
  });

  it("never reports a negative rest when heartbeats lag behind the task counts", () => {
    expect(workerBreakdown([crawl("a", "jenkins-io", "Running", 3)], 2).notOnCrawl).toBe(0);
  });
});

describe("workersNow", () => {
  it("names the share of the active workers, or the count alone when it isn't known", () => {
    expect(workersNow(3, 4)).toBe("3 of 4 workers on it now");
    expect(workersNow(0, 4)).toBe("0 of 4 workers on it now");
    expect(workersNow(1, null)).toBe("1 worker on it now");
    expect(workersNow(2, null)).toBe("2 workers on it now");
  });
});
