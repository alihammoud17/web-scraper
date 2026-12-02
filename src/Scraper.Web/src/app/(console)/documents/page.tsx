import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";

export const metadata: Metadata = { title: "Documents" };

/** Placeholder until the document pages (P11 step 9). */
export default function DocumentsPage() {
  return <PageHeader title="Documents" description="Every document the crawlers stored, with its versions. Arrives in step 9." />;
}
