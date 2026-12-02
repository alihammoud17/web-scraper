"use client";

import { useRouter } from "next/navigation";
import { cancelCrawl } from "@/app/(console)/actions";
import { ConfirmAction } from "@/components/common/confirm-action";

/** Admin: stop a pending or running crawl, after a confirmation; the page refreshes to show its new status. */
export function CancelCrawlButton({ id, siteId, onDone }: { readonly id: string; readonly siteId: string; readonly onDone?: () => void }) {
  const router = useRouter();
  return (
    <ConfirmAction
      label="Stop"
      title={`Stop the ${siteId} crawl?`}
      description="Its remaining tasks are skipped without a request to the site. Pages and documents already stored stay. To crawl again, start a new crawl."
      confirmLabel="Stop crawl"
      variant="destructive"
      run={() => cancelCrawl(id)}
      onDone={() => {
        router.refresh();
        onDone?.();
      }}
    />
  );
}
