import type { Metadata } from "next";
import { Pager } from "@/components/common/pager";
import { CancelCrawlButton } from "@/components/crawls/cancel-crawl-button";
import { CrawlTable } from "@/components/crawls/crawl-table";
import { PageHeader } from "@/components/page-header";
import { Button } from "@/components/ui/button";
import { apiFor, ok } from "@/lib/server/api";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";
import { isActiveJob } from "@/lib/status";
import { nativeControl } from "@/lib/native-control";

export const metadata: Metadata = { title: "Crawls" };

const STATUSES = ["Running", "Pending", "Completed", "Failed", "Cancelled"] as const;
const PAGE_SIZE = 25;

/** Admin: every crawl, filtered by site and status, with Stop on the ones still running. */
export default async function CrawlsPage({ searchParams }: PageProps<"/crawls">) {
  const session = await requireSession();
  const params = await searchParams;
  const one = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v) || undefined;
  const site = one(params.site);
  const status = STATUSES.find((s) => s === one(params.status));
  const page = Math.max(1, Number.parseInt(one(params.page) ?? "1", 10) || 1);

  const api = apiFor(session.accessToken);
  let data;
  try {
    const [crawls, sites] = await Promise.all([
      api.GET("/crawls", { params: { query: { ...(site ? { site } : {}), ...(status ? { status } : {}), page, pageSize: PAGE_SIZE } } }).then(ok),
      api.GET("/sites").then(ok),
    ]);
    data = { crawls, sites };
  } catch (error) {
    rethrowUnlessExpired(error);
  }
  const now = new Date().toISOString();
  const hrefFor = (p: number) => `/crawls?${new URLSearchParams({ ...(site ? { site } : {}), ...(status ? { status } : {}), page: String(p) })}`;

  return (
    <>
      <PageHeader guide="crawls" title="Crawls" description="Every crawl, newest first. Open one to follow it live; stop one that is still running." />
      <form className="mb-4 flex flex-wrap items-end gap-3" role="search" aria-label="Filter crawls" data-guide="crawls-filter">
        <label className="grid gap-1 text-sm">
          <span className="font-medium">Site</span>
          <select name="site" defaultValue={site ?? ""} className={`h-9 ${nativeControl}`}>
            <option value="">All sites</option>
            {data.sites.map((s) => <option key={s.id} value={s.id}>{s.id}</option>)}
          </select>
        </label>
        <label className="grid gap-1 text-sm">
          <span className="font-medium">Status</span>
          <select name="status" defaultValue={status ?? ""} className={`h-9 ${nativeControl}`}>
            <option value="">Any status</option>
            {STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
        </label>
        <Button type="submit" variant="outline">Filter</Button>
      </form>
      {data.crawls.items.length === 0 ? (
        <p className="rounded-md border bg-card px-4 py-6 text-muted-foreground">
          No crawls match. Start one from the dashboard, or clear the filters.
        </p>
      ) : (
        <div data-guide="crawls-table">
        <CrawlTable
          crawls={data.crawls.items}
          now={now}
          caption="Crawls, newest first"
          linkToDetail
          action={(c) => (isActiveJob(c.status) ? <CancelCrawlButton id={c.id} siteId={c.siteId} /> : null)}
        />
        </div>
      )}
      <Pager page={page} pageSize={PAGE_SIZE} total={data.crawls.total} hrefFor={hrefFor} noun="crawls" />
    </>
  );
}
