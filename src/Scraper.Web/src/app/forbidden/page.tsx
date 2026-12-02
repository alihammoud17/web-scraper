import type { Metadata } from "next";
import { ForbiddenView } from "@/components/forbidden-view";

export const metadata: Metadata = { title: "No access · Scraper console" };

export default function ForbiddenPage() {
  return <ForbiddenView />;
}
