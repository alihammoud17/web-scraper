import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";
import { DashboardLive } from "@/components/dashboard/dashboard-live";
import { getDashboard, type DashboardData } from "@/lib/server/dashboard";
import { requireSession, rethrowUnlessExpired } from "@/lib/server/session";

export const metadata: Metadata = { title: "Dashboard" };

/** First load on the server (no spinner on arrival); DashboardLive keeps it current. */
export default async function DashboardPage() {
  const session = await requireSession();
  let data: DashboardData;
  try {
    data = await getDashboard(session);
  } catch (error) {
    rethrowUnlessExpired(error);
  }
  return (
    <>
      <PageHeader
        guide="dashboard"
        title="Dashboard"
        description={session.role === "admin" ? "Crawl progress, the work queue and recent errors. Start crawls and retry dead letters here." : "Crawl progress, the work queue and recent errors, refreshed every few seconds."}
      />
      <DashboardLive initialData={data} isAdmin={session.role === "admin"} />
    </>
  );
}
