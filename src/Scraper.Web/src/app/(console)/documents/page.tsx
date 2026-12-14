import type { Metadata } from "next";
import Link from "next/link";
import { Ago } from "@/components/common/ago";
import { Pager } from "@/components/common/pager";
import { RemovedBadge } from "@/components/documents/removed-badge";
import { PageHeader } from "@/components/page-header";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCaption, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import type { DocumentSummary, SiteSummary } from "@/lib/api/types";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";
import { nativeControl } from "@/lib/native-control";

export const metadata: Metadata = { title: "Documents" };

const PAGE_SIZE = 25;
const STATUSES = [
  { value: "", label: "Active and removed" },
  { value: "active", label: "Active" },
  { value: "removed", label: "Removed" },
] as const;

/** Every stored document, most recently changed first; filters for site, status and change date (a GET form). */
export default async function DocumentsPage({ searchParams }: PageProps<"/documents">) {
  const session = await requireSession();
  const params = await searchParams;
  const one = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v) ?? "";
  const site = one(params.site);
  const status = STATUSES.some((s) => s.value === one(params.status)) ? one(params.status) : "";
  const from = /^\d{4}-\d{2}-\d{2}$/.test(one(params.from)) ? one(params.from) : "";
  const to = /^\d{4}-\d{2}-\d{2}$/.test(one(params.to)) ? one(params.to) : "";
  const page = Math.max(1, Number.parseInt(one(params.page) || "1", 10) || 1);

  const api = apiFor(session.accessToken);
  let sites: readonly SiteSummary[] = [];
  let docs: { readonly items: readonly DocumentSummary[]; readonly total: number } = { items: [], total: 0 };
  let error: string | null = null;
  try {
    sites = ok(await api.GET("/sites"));
    docs = ok(await api.GET("/documents", {
      params: {
        query: {
          ...(site ? { site } : {}),
          ...(status ? { status } : {}),
          // A day filter covers the whole day: from its start up to the next day's start (UTC).
          ...(from ? { from: `${from}T00:00:00Z` } : {}),
          ...(to ? { to: new Date(Date.parse(`${to}T00:00:00Z`) + 86_400_000).toISOString() } : {}),
          page,
          pageSize: PAGE_SIZE,
        },
      },
    }));
  } catch (e) {
    if (e instanceof ApiError) error = e.message;
    else rethrowUnlessExpired(e);
  }
  const siteName = (id: string) => sites.find((s) => s.id === id)?.name ?? id;
  const now = new Date().toISOString();
  const query = { ...(site ? { site } : {}), ...(status ? { status } : {}), ...(from ? { from } : {}), ...(to ? { to } : {}) };

  return (
    <>
      <PageHeader guide="documents" title="Documents" description="What the crawlers stored: one document per page, with every version of its content." />
      <form className="mb-4 flex flex-wrap items-end gap-3 text-sm" aria-label="Filter documents" data-guide="documents-filter">
        <label className="grid gap-1">
          <span className="font-medium">Site</span>
          <select name="site" defaultValue={site} className={`h-9 ${nativeControl}`}>
            <option value="">All sites</option>
            {sites.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select>
        </label>
        <label className="grid gap-1">
          <span className="font-medium">Status</span>
          <select name="status" defaultValue={status} className={`h-9 ${nativeControl}`}>
            {STATUSES.map((s) => <option key={s.value} value={s.value}>{s.label}</option>)}
          </select>
        </label>
        <label className="grid gap-1">
          <span className="font-medium">Changed from</span>
          <input type="date" name="from" defaultValue={from} className={`h-9 ${nativeControl}`} />
        </label>
        <label className="grid gap-1">
          <span className="font-medium">to</span>
          <input type="date" name="to" defaultValue={to} className={`h-9 ${nativeControl}`} />
        </label>
        <Button type="submit" variant="outline">Filter</Button>
      </form>
      {error && <p role="alert" className="mb-4 rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">{error}</p>}
      {docs.items.length === 0 && !error ? (
        <p className="rounded-md border bg-card px-4 py-6 text-muted-foreground">
          No documents match. Start a crawl from the dashboard, or widen the filters.
        </p>
      ) : (
        <div className="overflow-x-auto rounded-md border bg-card" data-guide="documents-table">
          <Table className="text-sm">
            <TableCaption className="sr-only">Documents, most recently changed first</TableCaption>
            <TableHeader>
              <TableRow>
                <TableHead scope="col">Title</TableHead>
                <TableHead scope="col">Site</TableHead>
                <TableHead scope="col">Kind</TableHead>
                <TableHead scope="col" className="text-right">Version</TableHead>
                <TableHead scope="col">Changed</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {docs.items.map((d) => (
                <TableRow key={d.id}>
                  <TableCell className="max-w-[34rem]">
                    <div className="flex items-center gap-2">
                      <Link href={`/documents/${d.id}` as never} className="truncate font-medium text-primary underline-offset-2 hover:underline">{d.title}</Link>
                      {d.removedAt && <RemovedBadge removedAt={d.removedAt} />}
                    </div>
                    <p className="truncate font-mono text-xs text-muted-foreground" title={d.url}>{d.url}</p>
                  </TableCell>
                  <TableCell className="condensed">{siteName(d.siteId)}</TableCell>
                  <TableCell className="text-muted-foreground">{d.kind}</TableCell>
                  <TableCell className="text-right">{d.currentVersion}</TableCell>
                  <TableCell><Ago iso={d.changedAt} now={now} /></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
      <Pager page={page} pageSize={PAGE_SIZE} total={docs.total} hrefFor={(p) => `/documents?${new URLSearchParams({ ...query, page: String(p) })}`} noun="documents" />
    </>
  );
}
