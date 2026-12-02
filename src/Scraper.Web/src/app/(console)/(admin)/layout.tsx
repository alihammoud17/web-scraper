import type { ReactNode } from "react";
import { ForbiddenView } from "@/components/forbidden-view";
import { requireSession } from "@/lib/server/session";

/**
 * Admin pages. proxy.ts already answers 403 to viewers; this second check keeps them out even if a matcher change
 * ever lets a request through (Next.js documents the proxy as not a security boundary).
 */
export default async function AdminLayout({ children }: Readonly<{ children: ReactNode }>) {
  const session = await requireSession();
  return session.role === "admin" ? children : <ForbiddenView />;
}
