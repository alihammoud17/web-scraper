import Link from "next/link";
import { Button } from "@/components/ui/button";

/** Shown to a viewer who opens an admin page (proxy.ts answers 403 with it; the admin layout is the second check). */
export function ForbiddenView() {
  return (
    <section className="grid max-w-[64ch] gap-3 py-4" aria-labelledby="forbidden-title">
      <h1 id="forbidden-title" className="text-2xl font-semibold tracking-tight">This page is for admins</h1>
      <p className="text-muted-foreground">
        Starting and stopping crawls and retrying dead letters need the admin role. You&apos;re signed in as a viewer, so
        you can follow crawls on the dashboard, search, and read documents.
      </p>
      <div>
        <Button asChild variant="outline" size="sm">
          <Link href="/">Back to the dashboard</Link>
        </Button>
      </div>
    </section>
  );
}
