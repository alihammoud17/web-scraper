import { Ago } from "@/components/common/ago";
import { Table, TableBody, TableCaption, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import type { CrawlTaskError } from "@/lib/api/types";

/** Tasks that are failing (retrying) or were dead-lettered, with the last error the worker recorded. */
export function ErrorTable({ errors, now, caption }: { readonly errors: readonly CrawlTaskError[]; readonly now: string; readonly caption: string }) {
  return (
    <div className="overflow-x-auto rounded-md border bg-card">
      <Table className="text-sm">
        <TableCaption className="sr-only">{caption}</TableCaption>
        <TableHeader>
          <TableRow>
            <TableHead scope="col">URL</TableHead>
            <TableHead scope="col">Status</TableHead>
            <TableHead scope="col" className="text-right">Attempts</TableHead>
            <TableHead scope="col">Last error</TableHead>
            <TableHead scope="col">When</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {errors.map((e) => (
            <TableRow key={e.taskId}>
              <TableCell className="max-w-[28rem] truncate font-mono text-xs" title={e.url}>{e.url}</TableCell>
              <TableCell className={e.status === "DeadLettered" ? "text-status-dead" : "text-status-failed"}>
                {e.status === "DeadLettered" ? "Dead-lettered" : "Retrying"}
              </TableCell>
              <TableCell className="text-right">{e.attemptCount}</TableCell>
              <TableCell className="max-w-[24rem] truncate" title={e.lastError ?? ""}>{e.lastError ?? "–"}</TableCell>
              <TableCell><Ago iso={e.completedAt} now={now} /></TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
