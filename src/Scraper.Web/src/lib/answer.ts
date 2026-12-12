/**
 * An /ask answer as plain-text blocks (P18b). The model writes text with [n] citations, inline `code` and at most one
 * fenced code block (prompts/ask-v1.md); nothing here produces HTML, so React renders any markup in it as text.
 */
export type Part = { readonly text: string } | { readonly code: string } | { readonly cite: readonly number[] };
export type Block = { readonly kind: "code"; readonly code: string } | { readonly kind: "paragraph"; readonly parts: readonly Part[] };

const FENCE = /```[^\n]*\n?([\s\S]*?)(?:```|$)/g;
const INLINE_CODE = /`([^`\n]+)`/g;
/** The same markers CitationCheck accepts: [2], [1][3] and [1, 3]; one or two digits, so [2024] stays text. */
const CITATION = /\[(\d{1,2}(?:\s*,\s*\d{1,2})*)\]/g;

export function parseAnswer(answer: string): Block[] {
  const blocks: Block[] = [];
  let last = 0;
  for (const fence of answer.matchAll(FENCE)) {
    blocks.push(...paragraphs(answer.slice(last, fence.index)));
    const code = fence[1]!.replace(/\n$/, "");
    if (code.trim() !== "") blocks.push({ kind: "code", code });
    last = fence.index + fence[0].length;
  }
  blocks.push(...paragraphs(answer.slice(last)));
  return blocks;
}

function paragraphs(text: string): Block[] {
  return text
    .split(/\n+/)
    .map((line) => line.trim())
    .filter((line) => line !== "")
    .map((line) => ({ kind: "paragraph" as const, parts: inline(line) }));
}

function inline(line: string): Part[] {
  const parts: Part[] = [];
  let last = 0;
  for (const code of line.matchAll(INLINE_CODE)) {
    parts.push(...citations(line.slice(last, code.index)));
    parts.push({ code: code[1]! });
    last = code.index + code[0].length;
  }
  parts.push(...citations(line.slice(last)));
  return parts;
}

function citations(text: string): Part[] {
  const parts: Part[] = [];
  let last = 0;
  for (const cite of text.matchAll(CITATION)) {
    if (cite.index > last) parts.push({ text: text.slice(last, cite.index) });
    parts.push({ cite: cite[1]!.split(",").map((n) => Number.parseInt(n.trim(), 10)) });
    last = cite.index + cite[0].length;
  }
  if (last < text.length) parts.push({ text: text.slice(last) });
  return parts;
}

/** A citation's URL when it is an absolute http(s) URL; anything else (javascript:, data:, relative) gets no link. */
export function sourceHref(url: string): string | null {
  try {
    const parsed = new URL(url);
    return parsed.protocol === "http:" || parsed.protocol === "https:" ? parsed.href : null;
  } catch {
    return null;
  }
}
