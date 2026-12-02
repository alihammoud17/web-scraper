import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";

export const metadata: Metadata = { title: "Dead letters" };

/** Placeholder until the admin pages (P11 step 7). */
export default function Page() {
  return <PageHeader title="Dead letters" description="Pages that failed for good, with their last error. Retry one once the cause is fixed." />;
}
