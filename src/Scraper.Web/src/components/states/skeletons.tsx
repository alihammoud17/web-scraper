import { Skeleton } from "@/components/ui/skeleton";

/** A page loading: its header and a table-shaped placeholder, so the layout doesn't jump when the data arrives. */
export function PageSkeleton({ rows = 8, label }: { readonly rows?: number; readonly label: string }) {
  return (
    <div role="status" aria-live="polite" className="grid gap-5">
      <span className="sr-only">{label}</span>
      <div className="grid gap-2">
        <Skeleton className="h-7 w-48" />
        <Skeleton className="h-4 w-full max-w-[60ch]" />
      </div>
      <TableSkeleton rows={rows} />
    </div>
  );
}

export function TableSkeleton({ rows = 8 }: { readonly rows?: number }) {
  return (
    <div className="overflow-hidden rounded-md border bg-card" aria-hidden>
      <div className="flex gap-6 border-b px-3 py-2.5">
        {[24, 16, 12, 20, 28].map((w, i) => <Skeleton key={i} className="h-3.5" style={{ width: `${w}%` }} />)}
      </div>
      {Array.from({ length: rows }, (_, r) => (
        <div key={r} className="flex gap-6 border-b px-3 py-3 last:border-b-0">
          {[24, 16, 12, 20, 28].map((w, i) => <Skeleton key={i} className="h-3.5" style={{ width: `${w - (r % 3) * 2}%` }} />)}
        </div>
      ))}
    </div>
  );
}

/** A document loading: title, metadata, a column of blocks and the side panel. */
export function DocumentSkeleton() {
  return (
    <div role="status" aria-live="polite" className="grid gap-6">
      <span className="sr-only">Loading the document</span>
      <div className="grid gap-2 border-b pb-4">
        <Skeleton className="h-8 w-2/3 max-w-xl" />
        <Skeleton className="h-4 w-80" />
      </div>
      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_20rem]" aria-hidden>
        <div className="grid max-w-[78ch] content-start gap-3">
          {[90, 100, 96, 70, 100, 84].map((w, i) => <Skeleton key={i} className="h-4" style={{ width: `${w}%` }} />)}
          <Skeleton className="mt-2 h-40 w-full" />
        </div>
        <div className="grid content-start gap-4">
          <Skeleton className="h-32 w-full" />
          <Skeleton className="h-24 w-full" />
        </div>
      </div>
    </div>
  );
}
