import Link from "next/link";
import { Ago } from "@/components/common/ago";
import type { SearchHit } from "@/lib/api/types";
import { Snippet } from "./snippet";

/** One search result: the title to the document, where it's from, its URL, the highlighted snippet. */
export function Hit({ hit, siteName, now }: { readonly hit: SearchHit; readonly siteName: string; readonly now: string }) {
  return (
    <li className="grid gap-1 border-b py-3 last:border-b-0">
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-0.5">
        <h2 className="text-lg font-semibold leading-snug">
          <Link href={`/documents/${hit.documentId}` as never} className="text-primary underline-offset-2 hover:underline">{hit.title}</Link>
        </h2>
        <span className="condensed flex gap-2 text-sm text-muted-foreground">
          <span>{siteName}</span>
          <span>{hit.kind}</span>
        </span>
      </div>
      <p translate="no" className="truncate font-mono text-xs text-muted-foreground" title={hit.url}>{hit.url}</p>
      <Snippet html={hit.snippet} />
      <p className="text-xs text-muted-foreground">Changed <Ago iso={hit.changedAt} now={now} /></p>
    </li>
  );
}
