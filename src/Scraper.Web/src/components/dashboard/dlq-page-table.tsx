"use client";

import { useRouter } from "next/navigation";
import type { DeadLetter } from "@/lib/api/types";
import { DeadLetterTable } from "./dead-letter-table";

/** The DLQ page's table: after a retry the server-rendered list is fetched again. */
export function DlqPageTable({ items, now }: { readonly items: readonly DeadLetter[]; readonly now: string }) {
  const router = useRouter();
  return <DeadLetterTable items={items} now={now} onChanged={() => router.refresh()} caption="Dead letters, newest first" />;
}
