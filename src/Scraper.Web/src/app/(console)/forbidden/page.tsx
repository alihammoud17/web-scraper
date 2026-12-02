import type { Metadata } from "next";
import { ForbiddenView } from "@/components/forbidden-view";

export const metadata: Metadata = { title: "No access" };

/** proxy.ts rewrites a viewer's admin-page request here (HTTP 403), inside the console so the navigation stays. */
export default function ForbiddenPage() {
  return <ForbiddenView />;
}
