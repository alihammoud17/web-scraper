import { Fragment } from "react";
import type { AskCitation } from "@/lib/api/types";
import { parseAnswer, sourceHref } from "@/lib/answer";

/**
 * An /ask answer as text: paragraphs, inline code, one code block, and each [n] as a link to citation n's source URL
 * (from the API, never from the answer). No HTML is built: markup in the answer shows as text.
 */
export function AnswerText({ answer, citations }: { readonly answer: string; readonly citations: readonly AskCitation[] }) {
  return (
    <div className="grid max-w-[68ch] gap-3 leading-relaxed">
      {parseAnswer(answer).map((block, b) =>
        block.kind === "code" ? (
          <pre key={b} translate="no" className="overflow-x-auto rounded-md border bg-muted px-3 py-2 font-mono text-sm leading-normal">
            <code>{block.code}</code>
          </pre>
        ) : (
          <p key={b} className="text-pretty break-words">
            {block.parts.map((part, i) =>
              "text" in part ? (
                <Fragment key={i}>{part.text}</Fragment>
              ) : "code" in part ? (
                <code key={i} translate="no" className="rounded-[3px] bg-muted px-1 py-px font-mono text-[0.9em]">{part.code}</code>
              ) : (
                <Fragment key={i}>{part.cite.map((n) => <Cite key={n} number={n} citation={citations.find((c) => c.number === n)} />)}</Fragment>
              ),
            )}
          </p>
        ),
      )}
    </div>
  );
}

function Cite({ number, citation }: { readonly number: number; readonly citation: AskCitation | undefined }) {
  const href = citation ? sourceHref(citation.url) : null;
  if (!citation || !href) return <>[{number}]</>;
  return (
    <a
      href={href}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={`Source ${number}: ${citation.title}`}
      className="mx-px rounded-[3px] font-mono text-[0.8em] font-semibold text-primary tabular-nums underline-offset-2 hover:underline"
    >
      [{number}]
    </a>
  );
}
