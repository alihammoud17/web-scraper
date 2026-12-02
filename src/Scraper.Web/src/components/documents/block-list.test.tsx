// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { BlockDto } from "@/lib/api/types";
import { BlockList, headingTag } from "./block-renderer";
import { RemovedBadge } from "./removed-badge";
import { fieldLabel, SiteFields } from "./site-fields";

afterEach(cleanup);

const base = { text: null, headingLevel: null, items: null, ordered: null, language: null, caption: null, header: null, rows: null };
const blocks: BlockDto[] = [
  { ...base, ordinal: 0, type: "heading", text: "Declarative Pipeline", headingLevel: 1 },
  { ...base, ordinal: 1, type: "paragraph", text: "A Jenkinsfile describes the build." },
  { ...base, ordinal: 2, type: "list", items: ["agent", "stages"], ordered: true },
  { ...base, ordinal: 3, type: "table", caption: "Options", header: ["Option", "Default"], rows: [["timeout", "none"], ["retry", "0"]] },
  { ...base, ordinal: 4, type: "code", text: "pipeline { agent any }", language: "jenkinsfile" },
];

describe("BlockList", () => {
  it("renders headings one level below the page title", () => {
    render(<BlockList blocks={blocks} />);
    expect(screen.getByRole("heading", { level: 2, name: "Declarative Pipeline" })).toBeTruthy();
    expect([headingTag(1), headingTag(3), headingTag(6), headingTag(null)]).toEqual(["h2", "h4", "h6", "h2"]);
  });

  it("renders a table as a table, with a caption and column headers", () => {
    render(<BlockList blocks={blocks} />);
    const table = screen.getByRole("table", { name: "Options" });
    expect(within(table).getAllByRole("columnheader").map((th) => [th.textContent, th.getAttribute("scope")])).toEqual([["Option", "col"], ["Default", "col"]]);
    expect(within(table).getAllByRole("row")).toHaveLength(3);
  });

  it("renders code as code with its language, and an ordered list as a numbered list", () => {
    const { container } = render(<BlockList blocks={blocks} />);
    expect(container.querySelector("pre code")?.textContent).toBe("pipeline { agent any }");
    expect(screen.getByText("Jenkinsfile")).toBeTruthy();
    expect(container.querySelector("ol li")?.textContent).toBe("agent");
  });
});

describe("RemovedBadge and SiteFields", () => {
  it("says Removed, with the time in its title", () => {
    render(<RemovedBadge removedAt="2026-12-02T09:30:00Z" />);
    expect(screen.getByText("Removed").getAttribute("title")).toBe("Removed from the site: 2026-12-02 09:30 UTC");
  });

  it("lists the site fields as words, without the shape's name", () => {
    render(<SiteFields fields={{ site: "jenkins-io", section: "Pipeline", pluginIds: ["git", "workflow-aggregator"], pageKind: "Doc" }} />);
    expect(screen.queryByText("Site")).toBeNull();
    expect(screen.getByText("Plugin ids").nextSibling?.textContent).toBe("git, workflow-aggregator");
    expect(fieldLabel("pageKind")).toBe("Page kind");
  });
});
