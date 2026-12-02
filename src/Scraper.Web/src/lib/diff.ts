import { diffArrays, diffWords } from "diff";
import type { BlockDto } from "@/lib/api/types";

/** A block's content as plain text, the way the comparison shows it. */
export function blockText(block: BlockDto): string {
  switch (block.type) {
    case "list":
      return (block.items ?? []).map((item) => `• ${item}`).join("\n");
    case "table":
      return [block.caption, (block.header ?? []).join(" | "), ...(block.rows ?? []).map((row) => row.join(" | "))]
        .filter((line): line is string => Boolean(line))
        .join("\n");
    default:
      return block.text ?? "";
  }
}

/** Two blocks are the same when their type and content are; the ordinal (position) doesn't count. */
export const blockKey = (block: BlockDto) => `${block.type}\u0000${block.language ?? ""}\u0000${block.headingLevel ?? ""}\u0000${blockText(block)}`;

export interface WordPart {
  readonly value: string;
  readonly added?: boolean;
  readonly removed?: boolean;
}

export type BlockChange =
  | { readonly kind: "same"; readonly before: BlockDto; readonly after: BlockDto }
  | { readonly kind: "removed"; readonly before: BlockDto }
  | { readonly kind: "added"; readonly after: BlockDto }
  | { readonly kind: "changed"; readonly before: BlockDto; readonly after: BlockDto; readonly words: readonly WordPart[] };

/**
 * Compares two versions block by block (LCS over the blocks' type and content, diffArrays), then pairs a removed block
 * with the added block of the same type right after it as one "changed" block, with a word-level diff inside.
 */
export function diffBlocks(before: readonly BlockDto[], after: readonly BlockDto[]): BlockChange[] {
  const parts = diffArrays(before.map(blockKey), after.map(blockKey));
  const changes: BlockChange[] = [];
  let i = 0;
  let j = 0;
  for (let p = 0; p < parts.length; p++) {
    const part = parts[p]!;
    const n = part.count ?? part.value.length;
    if (!part.added && !part.removed) {
      for (let k = 0; k < n; k++) changes.push({ kind: "same", before: before[i++]!, after: after[j++]! });
      continue;
    }
    if (part.removed) {
      const next = parts[p + 1];
      const removed = before.slice(i, i + n);
      i += n;
      const added = next?.added ? after.slice(j, j + (next.count ?? next.value.length)) : [];
      if (next?.added) {
        j += added.length;
        p++;
      }
      const pairs = Math.max(removed.length, added.length);
      for (let k = 0; k < pairs; k++) {
        const b = removed[k];
        const a = added[k];
        if (b && a && b.type === a.type) changes.push({ kind: "changed", before: b, after: a, words: diffWords(blockText(b), blockText(a)) });
        else {
          if (b) changes.push({ kind: "removed", before: b });
          if (a) changes.push({ kind: "added", after: a });
        }
      }
      continue;
    }
    for (let k = 0; k < n; k++) changes.push({ kind: "added", after: after[j++]! });
  }
  return changes;
}

export function summarize(changes: readonly BlockChange[]) {
  return {
    added: changes.filter((c) => c.kind === "added").length,
    removed: changes.filter((c) => c.kind === "removed").length,
    changed: changes.filter((c) => c.kind === "changed").length,
    same: changes.filter((c) => c.kind === "same").length,
  };
}
