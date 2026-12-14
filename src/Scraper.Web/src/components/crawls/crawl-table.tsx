import Link from "next/link";
import type { ReactNode } from "react";
import { Ago } from "@/components/common/ago";
import { JobStatus } from "@/components/common/job-status";
import { Table, TableBody, TableCaption, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import type { CrawlSummary } from "@/lib/api/types";
import { formatCount } from "@/lib/format";
import { TaskBar } from "./task-bar";

/** Crawls, newest first. Admins get a link to each crawl's live page and an optional action column. */
export function CrawlTable({ crawls, now, caption, linkToDetail, action }: {
  readonly crawls: readonly CrawlSummary[];
  readonly now: string;
  readonly caption: string;
  readonly linkToDetail: boolean;
  readonly action?: (crawl: CrawlSummary) => ReactNode;
}) {
  return (
    <div className="overflow-x-auto rounded-md border bg-card">
      <Table className="text-sm">
        <TableCaption className="sr-only">{caption}</TableCaption>
        <TableHeader>
          <TableRow>
            <TableHead scope="col">Site</TableHead>
            <TableHead scope="col">Status</TableHead>
            <TableHead scope="col">Mode</TableHead>
            <TableHead scope="col">Started</TableHead>
            <TableHead scope="col" className="w-[28%] min-w-40">Tasks</TableHead>
            <TableHead scope="col" className="hidden text-right md:table-cell">Workers</TableHead>
            <TableHead scope="col" className="text-right">Total</TableHead>
            {action && <TableHead scope="col"><span className="sr-only">Actions</span></TableHead>}
          </TableRow>
        </TableHeader>
        <TableBody>
          {crawls.map((crawl) => (
            <TableRow key={crawl.id}>
              <TableCell className="condensed font-medium">
                {linkToDetail ? (
                  <Link href={`/crawls/${crawl.id}` as never} className="text-primary underline-offset-2 hover:underline">{crawl.siteId}</Link>
                ) : (
                  crawl.siteId
                )}
              </TableCell>
              <TableCell><JobStatus status={crawl.status} /></TableCell>
              <TableCell className="text-muted-foreground">{crawl.mode}</TableCell>
              <TableCell><Ago iso={crawl.startedAt ?? crawl.requestedAt} now={now} /></TableCell>
              <TableCell><TaskBar counts={crawl.tasks} /></TableCell>
              {/* A running crawl's in-progress tasks are the workers on it now (one task per worker). */}
              <TableCell className="hidden text-right md:table-cell">{crawl.status === "Running" ? crawl.tasks.inProgress : <span className="text-muted-foreground">—</span>}</TableCell>
              <TableCell className="text-right">{formatCount(crawl.tasks.total)}</TableCell>
              {action && <TableCell className="text-right">{action(crawl)}</TableCell>}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
