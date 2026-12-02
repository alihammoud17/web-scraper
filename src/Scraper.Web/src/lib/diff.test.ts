import { describe, expect, it } from "vitest";
import type { BlockDto } from "@/lib/api/types";
import { blockText, diffBlocks, summarize } from "./diff";

let n = 0;
const base = { text: null, headingLevel: null, items: null, ordered: null, language: null, caption: null, header: null, rows: null };
const p = (text: string): BlockDto => ({ ...base, ordinal: n++, type: "paragraph", text });
const h = (text: string, level = 1): BlockDto => ({ ...base, ordinal: n++, type: "heading", text, headingLevel: level });
const table = (rows: string[][]): BlockDto => ({ ...base, ordinal: n++, type: "table", caption: "Options", header: ["Option", "Default"], rows });

describe("diffBlocks", () => {
  it("reports identical versions as unchanged blocks only", () => {
    const changes = diffBlocks([h("Title"), p("One.")], [h("Title"), p("One.")]);
    expect(changes.map((c) => c.kind)).toEqual(["same", "same"]);
  });

  it("finds an added and a removed block", () => {
    const changes = diffBlocks([h("Title"), p("Old note.")], [h("Title"), h("New section", 2)]);
    expect(summarize(changes)).toEqual({ added: 1, removed: 1, changed: 0, same: 1 }); // different types are not "changed"
  });

  it("pairs a rewritten paragraph as changed, with the changed words marked", () => {
    const changes = diffBlocks([p("Use the declarative syntax.")], [p("Use the scripted syntax.")]);
    const changed = changes[0];

    expect(changed?.kind).toBe("changed");
    const words = changed?.kind === "changed" ? changed.words : [];
    expect(words.filter((w) => w.removed).map((w) => w.value.trim())).toEqual(["declarative"]);
    expect(words.filter((w) => w.added).map((w) => w.value.trim())).toEqual(["scripted"]);
  });

  it("sees a changed table cell as a changed table", () => {
    const changes = diffBlocks([table([["timeout", "none"]])], [table([["timeout", "10 min"]])]);
    expect(changes.map((c) => c.kind)).toEqual(["changed"]);
  });

  it("keeps blocks after an insertion aligned", () => {
    const changes = diffBlocks([h("A"), p("B."), p("C.")], [h("A"), p("New."), p("B."), p("C.")]);
    expect(changes.map((c) => c.kind)).toEqual(["same", "added", "same", "same"]);
  });
});

describe("blockText", () => {
  it("turns lists and tables into readable lines", () => {
    expect(blockText({ ...base, ordinal: 0, type: "list", items: ["agent", "stages"], ordered: false })).toBe("• agent\n• stages");
    expect(blockText(table([["retry", "0"]]))).toBe("Options\nOption | Default\nretry | 0");
  });
});
