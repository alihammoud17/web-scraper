// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { AutoscalerStatus } from "@/lib/api/types";
import { AutoscalerPanel } from "./autoscaler-panel";

afterEach(cleanup);

const now = "2026-12-03T12:05:00Z";
const decision = { at: "2026-12-03T12:04:50Z", from: 2, to: 4, queueLength: 137, reason: "queue 137 ready, 20 per worker" };
const running: AutoscalerStatus = {
  state: "running", minWorkers: 2, maxWorkers: 4, messagesPerWorker: 20, currentWorkers: 2, targetWorkers: 4, queueLength: 137,
  updatedAt: now, recentDecisions: [decision],
};

describe("AutoscalerPanel", () => {
  it("shows current and target workers, the limits and the decisions while running", () => {
    render(<AutoscalerPanel status={running} now={now} />);

    expect(screen.getByTestId("autoscaler-workers").textContent).toBe("Workers 2 → 4");
    expect(screen.getByText(/min 2, max 4/).textContent).toContain("137 waiting now");
    const items = screen.getAllByRole("listitem");
    expect(items).toHaveLength(1);
    expect(items[0]?.textContent).toContain("2 → 4");
    expect(items[0]?.textContent).toContain("queue 137 ready, 20 per worker");
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("shows only the count when it holds", () => {
    render(<AutoscalerPanel status={{ ...running, targetWorkers: 2 }} now={now} />);

    expect(screen.getByTestId("autoscaler-workers").textContent).toBe("Workers 2");
  });

  it("says the worker count is fixed when stopped, and keeps the last decisions", () => {
    const stopped: AutoscalerStatus = {
      state: "stopped", minWorkers: null, maxWorkers: null, messagesPerWorker: null, currentWorkers: null, targetWorkers: null,
      queueLength: null, updatedAt: null, recentDecisions: [decision],
    };
    render(<AutoscalerPanel status={stopped} now={now} />);

    expect(screen.getByRole("status").textContent).toBe("Autoscaler stopped; worker count is fixed.");
    expect(screen.getAllByRole("listitem")).toHaveLength(1);
  });

  it("says so when there are no decisions yet", () => {
    render(<AutoscalerPanel status={{ ...running, targetWorkers: 2, recentDecisions: [] }} now={now} />);

    expect(screen.getByText("No scaling changes yet.")).toBeTruthy();
    expect(screen.queryByRole("list")).toBeNull();
  });

  it("says what the workers are on now: each running crawl's share, then the rest", () => {
    render(<AutoscalerPanel status={running} now={now} workers={{ crawls: [{ id: "a", siteId: "jenkins-io", workers: 2 }, { id: "b", siteId: "artifacthub", workers: 1 }], notOnCrawl: 1 }} />);

    expect(screen.getByTestId("autoscaler-breakdown").textContent).toBe("Now: jenkins-io 2 · artifacthub 1 · idle or other jobs 1");
  });

  it("leaves the line out when the worker count isn't known", () => {
    render(<AutoscalerPanel status={running} now={now} workers={null} />);

    expect(screen.queryByTestId("autoscaler-breakdown")).toBeNull();
  });
});
