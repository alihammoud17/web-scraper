"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { startTransition, useEffect } from "react";
import { Button } from "@/components/ui/button";

/**
 * What a page shows when it failed to render: what happened, what to do, and a reference to the server log entry
 * (Next.js's digest). Never the error's message or stack: those can carry internal details.
 * Try again re-fetches the server components (router.refresh) and resets the boundary together: reset() alone only
 * re-renders on the client, so a page whose server-side API call failed would fail again from the same result.
 */
export function ErrorState({ error, reset, what }: { readonly error: Error & { digest?: string }; readonly reset: () => void; readonly what: string }) {
  const router = useRouter();
  useEffect(() => {
    console.error(error);
  }, [error]);
  const retry = () =>
    startTransition(() => {
      router.refresh();
      reset();
    });
  return (
    <section role="alert" className="grid max-w-[64ch] gap-3 py-4">
      <h1 className="text-2xl font-semibold tracking-tight">{what} couldn&apos;t be loaded</h1>
      <p className="text-muted-foreground">
        The API answered with an error or didn&apos;t answer. Try again; if it keeps failing, check that the API and its
        database are up (<code className="font-mono text-sm">docker compose ps</code>).
      </p>
      {error.digest && <p className="font-mono text-xs text-muted-foreground">Reference {error.digest} (in the web server&apos;s log)</p>}
      <div className="flex gap-2">
        <Button onClick={retry}>Try again</Button>
        <Button asChild variant="outline"><Link href="/">Back to the dashboard</Link></Button>
      </div>
    </section>
  );
}
