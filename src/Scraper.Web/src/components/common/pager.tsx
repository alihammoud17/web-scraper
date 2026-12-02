import Link from "next/link";
import { formatCount } from "@/lib/format";
import { cn } from "@/lib/utils";

/** Previous / next links for a paged list, with where you are. Plain links: works without JavaScript. */
export function Pager({ page, pageSize, total, hrefFor, noun }: {
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
  readonly hrefFor: (page: number) => string;
  readonly noun: string;
}) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(total, page * pageSize);
  const link = (target: number, label: string, enabled: boolean) =>
    enabled ? (
      <Link href={hrefFor(target) as never} className="rounded-sm border bg-card px-2.5 py-1 hover:bg-accent">{label}</Link>
    ) : (
      <span aria-disabled className={cn("rounded-sm border px-2.5 py-1 text-muted-foreground opacity-60")}>{label}</span>
    );
  return (
    <nav aria-label="Pages" className="flex flex-wrap items-center justify-between gap-3 pt-3 text-sm">
      <p className="text-muted-foreground">
        {total === 0 ? `No ${noun}` : `${formatCount(from)}–${formatCount(to)} of ${formatCount(total)} ${noun}`}
      </p>
      {pages > 1 && (
        <div className="flex items-center gap-2">
          {link(page - 1, "Previous", page > 1)}
          <span className="text-muted-foreground">Page {page} of {pages}</span>
          {link(page + 1, "Next", page < pages)}
        </div>
      )}
    </nav>
  );
}
