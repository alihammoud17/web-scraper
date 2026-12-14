import type { Metadata } from "next";
import { Pager } from "@/components/common/pager";
import { PageHeader } from "@/components/page-header";
import { Hit } from "@/components/search/hit";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import type { SearchHit, SiteSummary } from "@/lib/api/types";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";
import { nativeControl } from "@/lib/native-control";

export const metadata: Metadata = { title: "Search" };

const PAGE_SIZE = 20;

/**
 * Full-text search: a plain GET form, so it works without JavaScript and every result page has its own URL. The API
 * ranks title > headings > body and code (ADR 0016) and sends highlighted snippets.
 */
export default async function SearchPage({ searchParams }: PageProps<"/search">) {
  const session = await requireSession();
  const params = await searchParams;
  const one = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v) ?? "";
  const q = one(params.q).trim().slice(0, 300);
  const site = one(params.site);
  const page = Math.max(1, Number.parseInt(one(params.page) || "1", 10) || 1);

  const api = apiFor(session.accessToken);
  let sites: readonly SiteSummary[] | undefined;
  let results: { readonly items: readonly SearchHit[]; readonly total: number } | undefined;
  let error: string | null = null;
  try {
    sites = ok(await api.GET("/sites"));
    if (q !== "") {
      results = ok(await api.GET("/search", { params: { query: { q, ...(site ? { site } : {}), page, pageSize: PAGE_SIZE } } }));
    }
  } catch (e) {
    if (e instanceof ApiError) error = e.message;
    else rethrowUnlessExpired(e);
  }
  const siteName = (id: string) => sites?.find((s) => s.id === id)?.name ?? id;
  const now = new Date().toISOString();
  const hrefFor = (p: number) => `/search?${new URLSearchParams({ q, ...(site ? { site } : {}), page: String(p) })}`;

  return (
    <>
      <PageHeader guide="search" title="Search" description="Every stored document, code blocks included: Jenkinsfiles, YAML, plugin ids." />
      <form role="search" aria-label="Search documents" data-guide="search-form" className="mb-6 grid gap-3 sm:grid-cols-[minmax(0,1fr)_14rem_auto] sm:items-end">
        <label className="grid gap-1.5 text-sm">
          <span className="font-medium">Words to find</span>
          <Input name="q" type="search" defaultValue={q} placeholder='withCredentials or "declarative pipeline"…' autoComplete="off" spellCheck={false} />
        </label>
        <label className="grid min-w-0 gap-1.5 text-sm">
          <span className="font-medium">Site</span>
          {/* w-full: a native select is as wide as its longest option, wider than its 14rem column. */}
          <select name="site" defaultValue={site} className={`h-9 w-full min-w-0 ${nativeControl}`}>
            <option value="">All sites</option>
            {sites?.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select>
        </label>
        <Button type="submit">Search</Button>
      </form>

      {error && <p role="alert" className="rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">{error}</p>}

      {q === "" && !error && (
        <div className="max-w-[68ch] rounded-md border bg-card px-4 py-4 text-sm text-muted-foreground">
          <p>Type words to find. Quotes match a phrase, a minus excludes a word, and <code className="font-mono">or</code> gives either:</p>
          <ul className="mt-2 list-disc pl-5">
            <li><code className="font-mono text-foreground">withCredentials</code> finds Jenkinsfiles that bind credentials</li>
            <li><code className="font-mono text-foreground">&quot;declarative pipeline&quot; -scripted</code> finds the phrase, without scripted pipelines</li>
            <li><code className="font-mono text-foreground">tekton or argo</code> finds either</li>
          </ul>
        </div>
      )}

      {results && results.total === 0 && (
        <p className="rounded-md border bg-card px-4 py-6 text-muted-foreground">
          Nothing matches “{q}”{site ? ` on ${siteName(site)}` : ""}. Try fewer words{site ? " or all sites" : ""}.
        </p>
      )}

      {results && results.total > 0 && (
        <section aria-label="Results" data-guide="search-results" className="rounded-md border bg-card px-4">
          <ol>
            {results.items.map((hit) => <Hit key={hit.documentId} hit={hit} siteName={siteName(hit.siteId)} now={now} />)}
          </ol>
        </section>
      )}
      {results && results.total > 0 && <Pager page={page} pageSize={PAGE_SIZE} total={results.total} hrefFor={hrefFor} noun="documents" />}
    </>
  );
}
