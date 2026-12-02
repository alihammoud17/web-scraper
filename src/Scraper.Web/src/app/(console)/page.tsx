import { requireSession } from "@/lib/server/session";

/** Placeholder until the dashboard (P11 step 7). */
export default async function DashboardPage() {
  const session = await requireSession();
  return (
    <main className="mx-auto max-w-prose p-8">
      <h1 className="text-2xl font-semibold">Dashboard</h1>
      <p className="mt-2">Signed in as {session.username} ({session.role}). The dashboard arrives in the next steps.</p>
    </main>
  );
}
