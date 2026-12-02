import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";

export const metadata: Metadata = { title: "Dashboard" };

/** Placeholder until the live dashboard (P11 step 7). */
export default function DashboardPage() {
  return (
    <PageHeader
      title="Dashboard"
      description="Crawl progress, the work queue and recent errors, refreshed every few seconds. Arrives in the next step."
    />
  );
}
