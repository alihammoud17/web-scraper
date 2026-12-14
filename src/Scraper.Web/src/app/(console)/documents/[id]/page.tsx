import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Ago } from "@/components/common/ago";
import { BlockRenderer } from "@/components/documents/block-renderer";
import { PageGuide } from "@/components/guide/page-guide";
import { MetricsTable } from "@/components/documents/metrics-table";
import { RemovedBadge } from "@/components/documents/removed-badge";
import { SiteFields } from "@/components/documents/site-fields";
import { VersionList } from "@/components/documents/version-list";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { isUuid } from "@/lib/server/crawls";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Document" };

function Aside({ title, children, guide }: { title: string; children: React.ReactNode; guide?: string }) {
  return (
    <section className="grid gap-2 rounded-md border bg-card p-3" aria-label={title} data-guide={guide}>
      <h2 className="condensed text-sm font-semibold">{title}</h2>
      {children}
    </section>
  );
}

/** One document: its current content as structured blocks, where it came from, its fields, counters and versions. */
export default async function DocumentPage({ params }: PageProps<"/documents/[id]">) {
  const session = await requireSession();
  const { id } = await params;
  if (!isUuid(id)) notFound();
  const api = apiFor(session.accessToken);
  let data;
  try {
    const [document, versions, metrics, sites] = await Promise.all([
      api.GET("/documents/{id}", { params: { path: { id } } }).then(ok),
      api.GET("/documents/{id}/versions", { params: { path: { id } } }).then(ok),
      api.GET("/documents/{id}/metrics", { params: { path: { id }, query: { limit: 20 } } }).then(ok),
      api.GET("/sites").then(ok),
    ]);
    data = { document, versions, metrics, sites };
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    rethrowUnlessExpired(error);
  }
  const { document: doc, versions, metrics, sites } = data;
  const now = new Date().toISOString();
  const siteName = sites.find((s) => s.id === doc.siteId)?.name ?? doc.siteId;

  return (
    <article className="grid grid-cols-[minmax(0,1fr)] gap-6">
      <header className="grid grid-cols-[minmax(0,1fr)] gap-2 border-b pb-4">
        <p className="text-sm"><Link href="/documents" className="text-primary underline-offset-2 hover:underline">Documents</Link></p>
        <div className="flex flex-wrap items-center gap-2">
          <h1 className="text-2xl font-semibold tracking-tight text-balance break-words">{doc.title}</h1>
          {doc.removedAt && <RemovedBadge removedAt={doc.removedAt} />}
        </div>
        <p className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted-foreground">
          <span className="condensed font-medium text-foreground">{siteName}</span>
          <span>{doc.kind}</span>
          <span>Version {doc.versionNumber}, captured <Ago iso={doc.capturedAt} now={now} /></span>
          {doc.publishedAt && <span>Published <Ago iso={doc.publishedAt} now={now} /></span>}
        </p>
        <p className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm" data-guide="document-source">
          <a href={doc.url} target="_blank" rel="noreferrer noopener" translate="no" className="max-w-full truncate font-mono text-xs text-primary underline-offset-2 hover:underline">
            {doc.url}
          </a>
          <Link href={`/pages/${doc.pageId}` as never} className="text-primary underline-offset-2 hover:underline">Raw fetch</Link>
        </p>
        {doc.removedAt && (
          <p className="text-sm text-muted-foreground">
            The page answered 404 or 410 on a later crawl. Its content stays here as it was last seen.
          </p>
        )}
        <PageGuide guide="document" />
      </header>
      <div className="grid grid-cols-[minmax(0,1fr)] gap-8 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <div className="min-w-0" data-guide="document-content">
          {doc.blocks.length > 0 ? <BlockRenderer blocks={doc.blocks} /> : <p className="text-muted-foreground">This version has no content blocks.</p>}
        </div>
        <aside className="grid content-start gap-4">
          <Aside title="Versions" guide="document-versions"><VersionList documentId={doc.id} versions={versions} now={now} /></Aside>
          <Aside title="Concepts">
            {doc.concepts.length === 0 ? (
              <p className="text-sm text-muted-foreground">None found.</p>
            ) : (
              <ul className="flex flex-wrap gap-1.5">
                {doc.concepts.map((c) => <li key={c} translate="no" className="rounded-sm border bg-muted/50 px-1.5 py-px font-mono text-xs">{c}</li>)}
              </ul>
            )}
          </Aside>
          <Aside title="Site fields"><SiteFields fields={doc.siteFields} /></Aside>
          <Aside title="Metrics" guide="document-metrics"><MetricsTable metrics={metrics} now={now} /></Aside>
          <p className="font-mono text-[0.6875rem] break-all text-muted-foreground" title="Content hash of this version">{doc.contentHash}</p>
        </aside>
      </div>
    </article>
  );
}
