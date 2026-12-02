import Link from "next/link";
import { Button } from "@/components/ui/button";

/** An unknown address, or a crawl, document or page that doesn't exist (any more). */
export function NotFoundView() {
  return (
    <section className="grid max-w-[64ch] gap-3 py-4" aria-labelledby="not-found-title">
      <h1 id="not-found-title" className="text-2xl font-semibold tracking-tight">Nothing here</h1>
      <p className="text-muted-foreground">
        This address doesn&apos;t match a page, or the crawl, document or page it points to doesn&apos;t exist. Links from
        an older crawl can point to documents that were never stored.
      </p>
      <div className="flex gap-2">
        <Button asChild variant="outline"><Link href="/">Dashboard</Link></Button>
        <Button asChild variant="outline"><Link href="/search">Search</Link></Button>
      </div>
    </section>
  );
}
