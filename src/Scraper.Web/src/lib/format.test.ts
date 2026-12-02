import { describe, expect, it } from "vitest";
import { absoluteTime, relativeTime } from "./format";

const now = new Date("2026-12-02T12:00:00Z");

describe("relativeTime", () => {
  it.each([
    ["2026-12-02T11:59:30Z", "just now"],
    ["2026-12-02T11:57:00Z", "3 min ago"],
    ["2026-12-02T10:00:00Z", "2 h ago"],
    ["2026-12-01T12:00:00Z", "1 day ago"],
    ["2026-11-28T12:00:00Z", "4 days ago"],
    ["not a date", ""],
  ])("%s → %s", (iso, expected) => {
    expect(relativeTime(iso, now)).toBe(expected);
  });
});

describe("absoluteTime", () => {
  it("prints UTC to the minute", () => {
    expect(absoluteTime("2026-12-02T10:41:07.123+00:00")).toBe("2026-12-02 10:41 UTC");
  });
});
