import type { ReactNode } from "react";
import { requireSession } from "@/lib/server/session";
import { logout } from "@/app/session-actions";

/** Everything behind the login. A temporary header until the console shell (P11 step 6). */
export default async function ConsoleLayout({ children }: Readonly<{ children: ReactNode }>) {
  const session = await requireSession();
  return (
    <>
      <header className="flex items-center justify-between gap-4 border-b px-4 py-2 text-sm">
        <span className="font-semibold">Scraper console</span>
        <span className="flex items-center gap-3">
          <span>
            {session.username} <span className="rounded border px-1.5 py-0.5 text-xs">{session.role}</span>
          </span>
          <form action={logout}>
            <button type="submit" className="underline">Sign out</button>
          </form>
        </span>
      </header>
      {children}
    </>
  );
}
