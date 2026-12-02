import { Ago } from "@/components/common/ago";
import type { MetricsDto } from "@/lib/api/types";
import { formatCount } from "@/lib/format";

const COLUMNS = [
  { key: "likes", label: "Likes" },
  { key: "views", label: "Views" },
  { key: "replies", label: "Replies" },
  { key: "stars", label: "Stars" },
] as const;

/** Counters seen at each crawl (kept out of the content hash, so they never create versions). Empty columns hidden. */
export function MetricsTable({ metrics, now }: { readonly metrics: readonly MetricsDto[]; readonly now: string }) {
  if (metrics.length === 0) return <p className="text-sm text-muted-foreground">This site has no counters for its pages.</p>;
  const shown = COLUMNS.filter((c) => metrics.some((m) => m[c.key] !== null && m[c.key] !== undefined));
  return (
    <table className="w-full text-sm">
      <caption className="sr-only">Metrics snapshots, newest first</caption>
      <thead>
        <tr className="text-left text-muted-foreground">
          <th scope="col" className="condensed py-1 font-medium">Seen</th>
          {shown.map((c) => <th key={c.key} scope="col" className="condensed py-1 text-right font-medium">{c.label}</th>)}
        </tr>
      </thead>
      <tbody>
        {metrics.map((m) => (
          <tr key={m.capturedAt} className="border-t">
            <td className="py-1"><Ago iso={m.capturedAt} now={now} /></td>
            {shown.map((c) => <td key={c.key} className="py-1 text-right">{m[c.key] === null || m[c.key] === undefined ? "–" : formatCount(m[c.key]!)}</td>)}
          </tr>
        ))}
      </tbody>
    </table>
  );
}
