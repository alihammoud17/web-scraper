import type { Metadata } from "next";
import { NotFoundView } from "@/components/states/not-found-view";

export const metadata: Metadata = { title: "Not found" };

/** An address no route matches. */
export default function NotFound() {
  return (
    <main className="mx-auto max-w-[1280px] px-4 py-10 md:px-6">
      <NotFoundView />
    </main>
  );
}
