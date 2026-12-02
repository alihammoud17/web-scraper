// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { StageCells, TaskBar } from "./task-bar";

afterEach(cleanup);

const counts = { queued: 10, inProgress: 0, succeeded: 30, failed: 0, deadLettered: 0, skipped: 10, total: 50 };

describe("TaskBar", () => {
  it("gives screen readers the counts and draws one segment per non-zero status, sized by share", () => {
    render(<TaskBar counts={counts} />);
    const bar = screen.getByRole("img");

    expect(bar.getAttribute("aria-label")).toBe("50 tasks: 10 queued, 30 succeeded, 10 skipped");
    expect(Array.from(bar.children).map((s) => (s as HTMLElement).style.width)).toEqual(["20%", "60%", "20%"]);
  });
});

describe("StageCells", () => {
  it("always shows all six statuses, so the layout doesn't jump as counts change", () => {
    render(<StageCells counts={counts} />);
    const cells = screen.getAllByRole("listitem");

    expect(cells.map((c) => c.textContent)).toEqual(["Queued10", "In progress0", "Succeeded30", "Skipped10", "Failed, retrying0", "Dead-lettered0"]);
  });
});
