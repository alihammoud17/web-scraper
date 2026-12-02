import type { ReactNode } from "react";
import { languageLabel } from "@/lib/code-languages";
import { CopyButton } from "./copy-button";

/** A code block as code: its language, a copy button, and the code (highlighted on the server, or plain). */
export function CodeBlock({ code, language, highlighted, detected = false }: {
  readonly code: string;
  readonly language: string | null | undefined;
  readonly highlighted?: ReactNode | null | undefined;
  /** The language was guessed from the code (the page didn't name one). */
  readonly detected?: boolean;
}) {
  return (
    <figure className="overflow-hidden rounded-md border bg-muted/40">
      <figcaption className="flex items-center justify-between border-b px-3 py-1 text-xs text-muted-foreground">
        <span className="condensed font-medium" {...(detected ? { title: "The page didn't name a language; detected from the code" } : {})}>
          {languageLabel(language)}
          {detected && <span className="font-normal"> (detected)</span>}
        </span>
        <CopyButton text={code} />
      </figcaption>
      <pre translate="no" className="overflow-x-auto px-3 py-2.5 font-mono text-[0.8125rem] leading-relaxed" tabIndex={0}>
        {highlighted ?? <code>{code}</code>}
      </pre>
    </figure>
  );
}
