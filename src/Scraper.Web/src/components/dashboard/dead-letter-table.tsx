"use client";

import { retryDeadLetter } from "@/app/(console)/actions";
import { Ago } from "@/components/common/ago";
import { ConfirmAction } from "@/components/common/confirm-action";
import { Table, TableBody, TableCaption, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import type { DeadLetter } from "@/lib/api/types";

/**
 * Admin: crawl tasks and index jobs that failed for good, with their last error and attempts, each with a confirmed Retry;
 * and query jobs that failed (their question instead of a URL, no site, no Retry: nobody waits for the answer any more).
 */
export function DeadLetterTable({ items, now, onChanged, caption }: {
  readonly items: readonly DeadLetter[];
  readonly now: string;
  readonly onChanged?: () => void;
  readonly caption: string;
}) {
  return (
    <div className="overflow-x-auto rounded-md border bg-card">
      <Table className="text-sm">
        <TableCaption className="sr-only">{caption}</TableCaption>
        <TableHeader>
          <TableRow>
            <TableHead scope="col">URL or question</TableHead>
            <TableHead scope="col">Kind</TableHead>
            <TableHead scope="col">Site</TableHead>
            <TableHead scope="col">Last error</TableHead>
            <TableHead scope="col" className="text-right">Attempts</TableHead>
            <TableHead scope="col">Dead-lettered</TableHead>
            <TableHead scope="col"><span className="sr-only">Actions</span></TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {items.map((d) => (
            <TableRow key={d.id}>
              {d.kind === "Query"
                ? <TableCell className="max-w-[26rem] truncate" title={d.queryText ?? ""}>{d.queryText}</TableCell>
                : <TableCell className="max-w-[26rem] truncate font-mono text-xs" title={d.url ?? ""}>{d.url}</TableCell>}
              <TableCell>{d.kind === "Index" ? "Index job" : d.kind === "Query" ? "Query job" : "Crawl"}</TableCell>
              <TableCell className="condensed">{d.siteId ?? "—"}</TableCell>
              <TableCell className="max-w-[22rem] truncate" title={d.lastError}>{d.lastError}</TableCell>
              <TableCell className="text-right">{d.attemptCount}</TableCell>
              <TableCell><Ago iso={d.deadLetteredAt} now={now} /></TableCell>
              <TableCell className="text-right">
                {d.kind !== "Query" && <ConfirmAction
                  label="Retry"
                  title={d.kind === "Index" ? "Retry this index job?" : "Retry this page?"}
                  description={d.kind === "Index"
                    ? `The chunks of ${d.url} go back into the index queue from attempt 1. Retry once the cause (${d.lastError}) is fixed.`
                    : `${d.url} goes back into the queue from attempt 1 and its crawl runs again. Retry once the cause (${d.lastError}) is fixed.`}
                  confirmLabel={d.kind === "Index" ? "Retry index job" : "Retry page"}
                  run={() => retryDeadLetter(d.id)}
                  {...(onChanged ? { onDone: () => onChanged() } : {})}
                />}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
