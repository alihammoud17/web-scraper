import { sanitizeSnippet } from "@/lib/sanitize";

/**
 * A search hit's snippet with its matches highlighted. The app's only dangerouslySetInnerHTML (ESLint allows it in
 * this file alone): the HTML is the API's snippet passed through the <mark>-only allowlist, server-side.
 */
export function Snippet({ html }: { readonly html: string }) {
  return (
    <p
      className="text-sm leading-relaxed text-muted-foreground [&_mark]:rounded-[2px] [&_mark]:bg-primary/15 [&_mark]:px-0.5 [&_mark]:font-medium [&_mark]:text-foreground"
      dangerouslySetInnerHTML={{ __html: sanitizeSnippet(html) }}
    />
  );
}
