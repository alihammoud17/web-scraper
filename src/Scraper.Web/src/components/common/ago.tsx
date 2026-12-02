import { absoluteTime, relativeTime } from "@/lib/format";

/** "3 min ago", with the exact UTC time on hover and in the markup. */
export function Ago({ iso, now }: { readonly iso: string | null | undefined; readonly now: string }) {
  if (!iso) return <span className="text-muted-foreground">–</span>;
  return (
    <time dateTime={iso} title={absoluteTime(iso)} className="whitespace-nowrap">
      {relativeTime(iso, new Date(now))}
    </time>
  );
}
