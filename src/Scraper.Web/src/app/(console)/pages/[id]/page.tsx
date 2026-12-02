import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Ago } from "@/components/common/ago";
import { PageHeader } from "@/components/page-header";
import { absoluteTime } from "@/lib/format";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { isUuid } from "@/lib/server/crawls";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Raw fetch" };

/** What the crawler actually received for a page: status, headers, validators, and the HTML as escaped text. */
export default async function RawPage({ params }: PageProps<"/pages/[id]">) {
  const session = await requireSession();
  const { id } = await params;
  if (!isUuid(id)) notFound();
  let raw;
  try {
    raw = ok(await apiFor(session.accessToken).GET("/pages/{id}/raw", { params: { path: { id } } }));
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    rethrowUnlessExpired(error);
  }
  const now = new Date().toISOString();
  const details: [string, React.ReactNode][] = [
    ["URL", <span key="u" className="font-mono text-xs break-all">{raw.url}</span>],
    ["Site", raw.siteId],
    ["Fetched", <span key="f"><Ago iso={raw.fetchedAt} now={now} /> ({absoluteTime(raw.fetchedAt)})</span>],
    ["Fetch mode", raw.fetchMode === "Browser" ? "Headless browser (rendered DOM)" : "Plain HTTP"],
    ["Status", String(raw.statusCode)],
    ["ETag", raw.eTag ?? "–"],
    ["Last-Modified", raw.lastModified ? absoluteTime(raw.lastModified) : "–"],
    ["Removed", raw.removedAt ? absoluteTime(raw.removedAt) : "No"],
  ];
  return (
    <>
      <PageHeader title="Raw fetch" description="The latest fetch of this page, as the crawler received it. Every fetch is kept in the database." />
      <div className="grid gap-6">
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 rounded-md border bg-card p-4 text-sm">
          {details.map(([k, v]) => (
            <div key={k} className="contents"><dt className="condensed text-muted-foreground">{k}</dt><dd className="min-w-0">{v}</dd></div>
          ))}
        </dl>
        <section className="grid gap-2" aria-labelledby="raw-headers">
          <h2 id="raw-headers" className="text-lg font-semibold">Response headers</h2>
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 rounded-md border bg-card p-4 font-mono text-xs">
            {Object.entries(raw.headers).map(([k, v]) => (
              <div key={k} className="contents"><dt className="text-muted-foreground">{k}</dt><dd className="break-all">{v}</dd></div>
            ))}
          </dl>
        </section>
        <section className="grid gap-2" aria-labelledby="raw-html">
          <h2 id="raw-html" className="text-lg font-semibold">HTML</h2>
          {raw.rawHtml ? (
            <pre translate="no" tabIndex={0} className="max-h-[32rem] overflow-auto rounded-md border bg-muted/40 p-3 font-mono text-xs whitespace-pre-wrap break-all">
              {raw.rawHtml}
            </pre>
          ) : (
            <p className="text-muted-foreground">No body was stored for this fetch (a 304, a redirect, or not HTML).</p>
          )}
        </section>
      </div>
    </>
  );
}
