import { describe, expect, it } from "vitest";
import { describeCounts, isActiveJob, jobTone } from "./status";

const counts = { queued: 2, inProgress: 1, succeeded: 40, failed: 0, deadLettered: 1, skipped: 3, total: 47 };

describe("describeCounts", () => {
  it("names every non-zero status, in the order work moves", () => {
    expect(describeCounts(counts)).toBe("47 tasks: 2 queued, 1 in progress, 40 succeeded, 3 skipped, 1 dead-lettered");
  });

  it("says when there are no tasks", () => {
    expect(describeCounts({ queued: 0, inProgress: 0, succeeded: 0, failed: 0, deadLettered: 0, skipped: 0, total: 0 })).toBe("No tasks yet");
  });
});

describe("job status", () => {
  it("maps statuses to tones (success is Jenkins blue, a cancelled crawl is quiet grey)", () => {
    expect(["Running", "Completed", "Failed", "Cancelled", "Pending"].map(jobTone)).toEqual(["running", "succeeded", "failed", "skipped", "queued"]);
  });

  it("treats pending and running as active", () => {
    expect(["Pending", "Running", "Completed", "Cancelled"].map(isActiveJob)).toEqual([true, true, false, false]);
  });
});
