import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { CrawlLive } from "@/components/crawls/crawl-live";
import { PageHeader } from "@/components/page-header";
import { ApiError } from "@/lib/server/api-errors";
import { getCrawl, isUuid, type CrawlView } from "@/lib/server/crawls";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Crawl" };

/** Admin: one crawl's live progress, its errors, and Stop while it runs. */
export default async function CrawlPage({ params }: PageProps<"/crawls/[id]">) {
  const session = await requireSession();
  const { id } = await params;
  if (!isUuid(id)) notFound();
  let view: CrawlView;
  try {
    view = await getCrawl(session, id);
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    rethrowUnlessExpired(error);
  }
  return (
    <>
      <p className="mb-2 text-sm"><Link href="/crawls" className="text-primary underline-offset-2 hover:underline">Crawls</Link></p>
      <PageHeader guide="crawl" title={`Crawl of ${view.crawl.siteId}`} description="Counts by task status, refreshed every 5 s while it runs, and the tasks that are failing." />
      <CrawlLive initial={view} />
    </>
  );
}
