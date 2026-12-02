import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";

export const metadata: Metadata = { title: "Crawls" };

/** Placeholder until the admin pages (P11 step 7). */
export default function Page() {
  return <PageHeader title="Crawls" description="Start, follow and stop crawls of the configured sites." />;
}
