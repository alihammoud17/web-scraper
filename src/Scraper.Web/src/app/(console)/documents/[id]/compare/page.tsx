import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Ago } from "@/components/common/ago";
import { BlockDiff } from "@/components/documents/block-diff";
import { PageHeader } from "@/components/page-header";
import type { DocumentVersionResponse } from "@/lib/api/types";
import { diffBlocks, summarize } from "@/lib/diff";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError } from "@/lib/server/api-errors";
import { isUuid } from "@/lib/server/crawls";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Compare versions" };

/** Two versions of a document compared block by block (defaults: the current one against the one before). */
export default async function ComparePage({ params, searchParams }: PageProps<"/documents/[id]/compare">) {
  const session = await requireSession();
  const { id } = await params;
  if (!isUuid(id)) notFound();
  const sp = await searchParams;
  const num = (v: string | string[] | undefined) => Number.parseInt((Array.isArray(v) ? v[0] : v) ?? "", 10);
  const api = apiFor(session.accessToken);

  type View =
    | { readonly kind: "pair"; readonly before: DocumentVersionResponse; readonly after: DocumentVersionResponse }
    | { readonly kind: "no-pair"; readonly versionCount: number };
  let view: View;
  try {
    const versions = ok(await api.GET("/documents/{id}/versions", { params: { path: { id } } }));
    const current = versions.find((v) => v.isCurrent) ?? versions[0];
    if (!current) notFound();
    let to = Number.isNaN(num(sp.to)) ? current.versionNumber : num(sp.to);
    let from = Number.isNaN(num(sp.from)) ? to - 1 : num(sp.from);
    if (from > to) [from, to] = [to, from];
    if (from < 1 || from === to) {
      view = { kind: "no-pair", versionCount: versions.length };
    } else {
      const [before, after] = await Promise.all([
        api.GET("/documents/{id}/versions/{number}", { params: { path: { id, number: from } } }).then(ok),
        api.GET("/documents/{id}/versions/{number}", { params: { path: { id, number: to } } }).then(ok),
      ]);
      view = { kind: "pair", before, after };
    }
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) notFound();
    rethrowUnlessExpired(error);
  }
  if (view.kind === "no-pair") {
    return (
      <>
        <PageHeader title="Compare versions" description="Pick two different versions of the document." />
        <p className="text-muted-foreground">
          This document has {view.versionCount === 1 ? "one version only" : "no such pair of versions"}.{" "}
          <Link href={`/documents/${id}` as never} className="text-primary underline">Back to the document</Link>
        </p>
      </>
    );
  }
  const { before, after } = view;
  const changes = diffBlocks(before.blocks, after.blocks);
  const s = summarize(changes);
  const now = new Date().toISOString();

  return (
    <>
      <p className="mb-2 text-sm"><Link href={`/documents/${id}` as never} className="text-primary underline-offset-2 hover:underline">{after.title}</Link></p>
      <PageHeader
        title={`Version ${before.versionNumber} → version ${after.versionNumber}`}
        description={
          <>
            Captured <Ago iso={before.capturedAt} now={now} /> and <Ago iso={after.capturedAt} now={now} />.{" "}
            {s.added + s.removed + s.changed === 0
              ? "Their blocks are the same (the hash also covers fields such as the title)."
              : `${s.changed} changed, ${s.added} added, ${s.removed} removed, ${s.same} unchanged.`}
          </>
        }
      />
      {before.title !== after.title && (
        <p className="mb-3 text-sm">Title: <del className="text-status-failed">{before.title}</del> → <ins className="text-status-succeeded no-underline">{after.title}</ins></p>
      )}
      <div className="mb-2 hidden grid-cols-2 gap-6 px-3 text-sm font-medium text-muted-foreground lg:grid">
        <span>Version {before.versionNumber} (older)</span>
        <span>Version {after.versionNumber} (newer)</span>
      </div>
      <BlockDiff changes={changes} />
    </>
  );
}
