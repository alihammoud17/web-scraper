import type { Metadata } from "next";
import { PageHeader } from "@/components/page-header";

export const metadata: Metadata = { title: "Search" };

/** Placeholder until search (P11 step 8). */
export default function SearchPage() {
  return <PageHeader title="Search" description="Full-text search over every crawled document, code blocks included. Arrives in step 8." />;
}
