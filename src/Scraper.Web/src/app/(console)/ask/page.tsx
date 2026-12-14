import type { Metadata } from "next";
import { askQuestion } from "@/app/(console)/actions";
import { AskForm } from "@/components/ask/ask-form";
import { PageHeader } from "@/components/page-header";
import type { SiteSummary } from "@/lib/api/types";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Ask" };

/**
 * Ask (P18b): a question answered from the crawled sources by POST /ask, through a Server Action (each question is a
 * paid model call, so it never sits in a URL that a reload or prefetch would ask again).
 */
export default async function AskPage() {
  const session = await requireSession();
  let sites: readonly SiteSummary[] = [];
  let error: string | null = null;
  try {
    sites = ok(await apiFor(session.accessToken).GET("/sites"));
  } catch (e) {
    if (e instanceof ApiError) error = e.message;
    else rethrowUnlessExpired(e);
  }

  return (
    <>
      <PageHeader guide="ask" title="Ask" description="Questions about Jenkins and CI/CD, answered from the crawled sources with a citation for each sentence." />
      {error && <p role="alert" className="mb-6 rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">{error}</p>}
      <AskForm sites={sites} action={askQuestion} />
    </>
  );
}
