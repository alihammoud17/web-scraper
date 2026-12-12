import { Snippet } from "@/components/search/snippet";
import type { AskCitation } from "@/lib/api/types";
import { sourceHref } from "@/lib/answer";

/** The cited sources, numbered as in the answer: the title opens the source page, then where it's from and its licence. */
export function Sources({ citations, siteName }: { readonly citations: readonly AskCitation[]; readonly siteName: (id: string) => string }) {
  return (
    <section aria-labelledby="sources-heading" className="grid gap-2">
      <h2 id="sources-heading" className="text-lg font-semibold">Sources</h2>
      <ol className="rounded-md border bg-card px-4">
        {citations.map((c) => {
          const href = sourceHref(c.url);
          return (
            <li key={c.number} className="grid grid-cols-[2rem_minmax(0,1fr)] gap-x-2 border-b py-3 last:border-b-0">
              <span className="font-mono font-semibold text-primary tabular-nums">[{c.number}]</span>
              <div className="grid min-w-0 gap-1">
                <h3 className="font-semibold leading-snug break-words">
                  {href ? (
                    <a href={href} target="_blank" rel="noopener noreferrer" className="text-primary underline-offset-2 hover:underline">{c.title}</a>
                  ) : (
                    c.title
                  )}
                </h3>
                <p className="condensed flex flex-wrap gap-x-3 text-sm text-muted-foreground">
                  <span>{siteName(c.siteId)}</span>
                  {c.headingPath.length > 0 && <span className="break-words">{c.headingPath.join(" › ")}</span>}
                </p>
                <Snippet html={c.snippet} />
                <p className="text-xs text-muted-foreground">Licence: {c.licence}</p>
              </div>
            </li>
          );
        })}
      </ol>
    </section>
  );
}
