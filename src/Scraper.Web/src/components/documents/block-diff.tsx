import type { BlockDto } from "@/lib/api/types";
import { blockText, type BlockChange, type WordPart } from "@/lib/diff";
import { cn } from "@/lib/utils";

const LABEL = { added: "added", removed: "removed", changed: "changed", same: "unchanged" } as const;
const NOUN: Record<string, string> = { heading: "Heading", paragraph: "Paragraph", list: "List", code: "Code", table: "Table" };

function Text({ block, words, side }: { block: BlockDto; words?: readonly WordPart[]; side: "before" | "after" }) {
  const mono = block.type === "code" || block.type === "table";
  return (
    <div className={cn("whitespace-pre-wrap break-words", mono ? "font-mono text-xs" : "text-sm", block.type === "heading" && "font-semibold")}>
      {words
        ? words
            .filter((w) => (side === "before" ? !w.added : !w.removed))
            .map((w, i) =>
              w.added || w.removed ? (
                <mark key={i} className={cn("rounded-[2px] px-0.5 text-foreground", w.added ? "bg-status-succeeded/20 underline decoration-status-succeeded" : "bg-status-failed/15 line-through decoration-status-failed")}>
                  {w.value}
                </mark>
              ) : (
                <span key={i}>{w.value}</span>
              ),
            )
        : blockText(block)}
    </div>
  );
}

function Row({ change }: { change: BlockChange }) {
  const before = change.kind === "added" ? null : change.before;
  const after = change.kind === "removed" ? null : change.after;
  const words = change.kind === "changed" ? change.words : undefined;
  const tone = { added: "border-l-status-succeeded", removed: "border-l-status-failed", changed: "border-l-status-running", same: "border-l-transparent" }[change.kind];
  return (
    <li className={cn("grid gap-2 border-b border-l-2 py-2.5 pr-3 pl-3 last:border-b-0 lg:grid-cols-2 lg:gap-6", tone)}>
      <p className="condensed text-xs font-medium text-muted-foreground lg:col-span-2">{NOUN[(before ?? after)!.type] ?? "Block"} {LABEL[change.kind]}</p>
      <div aria-label="Older version" className={cn(!before && "hidden lg:block")}>
        {before ? <Text block={before} side="before" {...(words ? { words } : {})} /> : <span className="text-sm text-muted-foreground">–</span>}
      </div>
      <div aria-label="Newer version" className={cn(!after && "hidden lg:block")}>
        {after ? <Text block={after} side="after" {...(words ? { words } : {})} /> : <span className="text-sm text-muted-foreground">–</span>}
      </div>
    </li>
  );
}

/**
 * Two versions side by side (stacked below 1024 px): added, removed and changed blocks with word-level marks, colour
 * plus a label and strike-through or underline (never colour alone). Runs of unchanged blocks fold into a summary.
 */
export function BlockDiff({ changes }: { readonly changes: readonly BlockChange[] }) {
  const groups: (BlockChange | BlockChange[])[] = [];
  for (const change of changes) {
    const last = groups.at(-1);
    if (change.kind === "same" && Array.isArray(last)) last.push(change);
    else groups.push(change.kind === "same" ? [change] : change);
  }
  return (
    <ol className="rounded-md border bg-card">
      {groups.map((group, i) =>
        Array.isArray(group) ? (
          group.length <= 2 ? (
            group.map((c, k) => <Row key={`${i}-${k}`} change={c} />)
          ) : (
            <li key={i} className="border-b px-3 py-2 last:border-b-0">
              <details>
                <summary className="cursor-pointer text-sm text-muted-foreground">{group.length} unchanged blocks</summary>
                <ol className="mt-2">{group.map((c, k) => <Row key={k} change={c} />)}</ol>
              </details>
            </li>
          )
        ) : (
          <Row key={i} change={group} />
        ),
      )}
    </ol>
  );
}
