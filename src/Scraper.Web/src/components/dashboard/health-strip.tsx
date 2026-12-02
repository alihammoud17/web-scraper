import type { HealthView } from "@/lib/server/dashboard";
import { formatCount } from "@/lib/format";
import { cn } from "@/lib/utils";

/** The pipeline's moving parts in one line: the three stores, how much work is waiting, and how many workers run. */
export function HealthStrip({ view }: { readonly view: HealthView }) {
  if (!view.reachable) {
    return (
      <p role="status" className="rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">
        The API isn&apos;t answering, so these numbers may be stale. The dashboard keeps trying every few seconds.
      </p>
    );
  }
  const h = view.health;
  const deps = [
    { name: "PostgreSQL", state: h.postgres },
    { name: "Redis", state: h.redis },
    { name: "RabbitMQ", state: h.rabbitmq },
  ];
  return (
    <dl className="flex flex-wrap items-stretch divide-x rounded-md border bg-card text-sm">
      {deps.map((d) => (
        <div key={d.name} className="flex items-center gap-2 px-3 py-2">
          <dt className="condensed text-muted-foreground">{d.name}</dt>
          <dd className={cn("font-medium", d.state === "healthy" ? "text-foreground" : "text-status-failed")}>
            <span aria-hidden className={cn("mr-1.5 inline-block size-1.5 rounded-full align-middle", d.state === "healthy" ? "bg-status-succeeded" : "bg-status-failed")} />
            {d.state === "healthy" ? "Up" : "Down"}
          </dd>
        </div>
      ))}
      <div className="flex items-center gap-2 px-3 py-2">
        <dt className="condensed text-muted-foreground">Waiting in queue</dt>
        <dd className="font-semibold">{h.queueLength === null ? "–" : formatCount(h.queueLength)}</dd>
      </div>
      <div className="flex items-center gap-2 px-3 py-2">
        <dt className="condensed text-muted-foreground">Workers</dt>
        <dd className="font-semibold">{formatCount(h.activeWorkers)}</dd>
      </div>
    </dl>
  );
}
