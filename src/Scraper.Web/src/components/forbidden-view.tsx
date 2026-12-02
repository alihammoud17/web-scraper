import Link from "next/link";

/** Shown to a viewer who opens an admin page (proxy.ts answers 403 with it; the admin layout is the second check). */
export function ForbiddenView() {
  return (
    <main className="mx-auto grid max-w-prose gap-3 p-8">
      <h1 className="text-2xl font-semibold">You don&apos;t have access to this page</h1>
      <p>Crawl control and the dead-letter queue are for admins. You&apos;re signed in as a viewer.</p>
      <p>
        <Link href="/" className="underline">Back to the dashboard</Link>
      </p>
    </main>
  );
}
