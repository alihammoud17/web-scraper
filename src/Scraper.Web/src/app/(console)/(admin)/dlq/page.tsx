import type { Metadata } from "next";
import { Pager } from "@/components/common/pager";
import { DlqPageTable } from "@/components/dashboard/dlq-page-table";
import { PageHeader } from "@/components/page-header";
import { apiFor, ok } from "@/lib/server/api";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Dead letters" };

const PAGE_SIZE = 25;

/** Admin: every open dead letter (failed for good, not retried yet), with a confirmed Retry. */
export default async function DlqPage({ searchParams }: PageProps<"/dlq">) {
  const session = await requireSession();
  const raw = (await searchParams).page;
  const page = Math.max(1, Number.parseInt((Array.isArray(raw) ? raw[0] : raw) ?? "1", 10) || 1);
  let data;
  try {
    data = ok(await apiFor(session.accessToken).GET("/dlq", { params: { query: { page, pageSize: PAGE_SIZE } } }));
  } catch (error) {
    rethrowUnlessExpired(error);
  }
  return (
    <>
      <PageHeader
        guide="dlq"
        title="Dead letters"
        description="Pages that failed for good or ran out of retries, with their last error. Fix the cause, then retry: the page goes back into the queue from attempt 1."
      />
      {data.items.length === 0 ? (
        <p className="rounded-md border bg-card px-4 py-6 text-muted-foreground">
          No dead letters. Every page either succeeded or is still being retried.
        </p>
      ) : (
        <div data-guide="dlq-table"><DlqPageTable items={data.items} now={new Date().toISOString()} /></div>
      )}
      <Pager page={page} pageSize={PAGE_SIZE} total={data.total} hrefFor={(p) => `/dlq?page=${p}`} noun="dead letters" />
    </>
  );
}
