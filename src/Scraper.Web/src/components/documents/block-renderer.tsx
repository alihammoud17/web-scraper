import { createElement, type ReactNode } from "react";
import type { BlockDto } from "@/lib/api/types";
import { detectLanguage } from "@/lib/code-languages";
import { highlight } from "@/lib/server/highlight";
import { CodeBlock } from "./code-block";

type HeadingTag = "h2" | "h3" | "h4" | "h5" | "h6";

/** The page's h1 is the document's title, so a block heading of level n is rendered one level lower (h1 → h2). */
export const headingTag = (level: number | null | undefined): HeadingTag => `h${Math.min(6, Math.max(2, (level ?? 1) + 1))}` as HeadingTag;

/**
 * The cleaned blocks as the crawler stored them: headings, paragraphs, lists, tables as tables, code as code. Never
 * flattened text; this is the structure Phase 2 (RAG) uses too.
 */
export async function BlockRenderer({ blocks }: { readonly blocks: readonly BlockDto[] }) {
  // Highlight every code block first (Shiki, on the server), then render plain components.
  const highlighted = new Map<number, ReactNode | null>(
    await Promise.all(blocks.filter((b) => b.type === "code").map(async (b) => [b.ordinal, await highlight(b.text ?? "", b.language ?? detectLanguage(b.text ?? ""))] as const)),
  );
  return <BlockList blocks={blocks} highlighted={highlighted} />;
}

export function BlockList({ blocks, highlighted }: { readonly blocks: readonly BlockDto[]; readonly highlighted?: ReadonlyMap<number, ReactNode | null> }) {
  return <div className="grid max-w-[78ch] grid-cols-[minmax(0,1fr)] gap-4">{blocks.map((block) => <Block key={block.ordinal} block={block} highlighted={highlighted?.get(block.ordinal)} />)}</div>;
}

function Block({ block, highlighted }: { readonly block: BlockDto; readonly highlighted: ReactNode | null | undefined }) {
  switch (block.type) {
    case "heading": {
      const tag = headingTag(block.headingLevel);
      const size = { h2: "text-xl", h3: "text-lg", h4: "text-base", h5: "text-base", h6: "text-sm" }[tag];
      return createElement(tag, { className: `${size} mt-2 font-semibold tracking-tight` }, block.text);
    }
    case "paragraph":
      return <p className="leading-relaxed">{block.text}</p>;
    case "list": {
      const items = (block.items ?? []).map((item, i) => <li key={i}>{item}</li>);
      return block.ordered ? <ol className="grid list-decimal gap-1 pl-6">{items}</ol> : <ul className="grid list-disc gap-1 pl-6">{items}</ul>;
    }
    case "table":
      return (
        <div className="overflow-x-auto rounded-md border" tabIndex={0} role="region" aria-label={block.caption ?? "Table"}>
          <table className="w-full text-sm">
            {block.caption && <caption className="border-b px-3 py-2 text-left font-medium">{block.caption}</caption>}
            {(block.header?.length ?? 0) > 0 && (
              <thead className="bg-muted/50">
                <tr>{block.header!.map((h, i) => <th key={i} scope="col" className="px-3 py-1.5 text-left font-semibold">{h}</th>)}</tr>
              </thead>
            )}
            <tbody>
              {(block.rows ?? []).map((row, r) => (
                <tr key={r} className="border-t align-top">
                  {row.map((cell, c) => <td key={c} className="px-3 py-1.5">{cell}</td>)}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      );
    case "code": {
      const detected = block.language ? null : detectLanguage(block.text ?? "");
      return <CodeBlock code={block.text ?? ""} language={block.language ?? detected} detected={detected !== null} highlighted={highlighted} />;
    }
    default:
      return block.text ? <p>{block.text}</p> : null;
  }
}
