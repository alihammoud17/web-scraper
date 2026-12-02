import type { ReactNode } from "react";
import { Sidebar } from "@/components/shell/sidebar";
import { Topbar } from "@/components/shell/topbar";
import { navFor } from "@/lib/auth/routes";
import { requireSession } from "@/lib/server/session";

/** Everything behind the login: the navy sidebar, the top bar, and the page. */
export default async function ConsoleLayout({ children }: Readonly<{ children: ReactNode }>) {
  const session = await requireSession();
  const items = navFor(session.role);
  return (
    <div className="flex min-h-dvh">
      <a href="#main" className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-50 focus:rounded-sm focus:bg-card focus:px-3 focus:py-2 focus:shadow-lg">
        Skip to content
      </a>
      <Sidebar items={items} />
      <div className="flex min-w-0 flex-1 flex-col">
        <Topbar session={session} items={items} />
        <main id="main" className="mx-auto w-full max-w-[1280px] flex-1 px-4 py-6 md:px-6">
          {children}
        </main>
      </div>
    </div>
  );
}
