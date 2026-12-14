"use client";

import Link from "next/link";
import { useActionState, useEffect, useRef } from "react";
import type { ActionResult } from "@/app/(console)/actions";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import type { SiteSummary } from "@/lib/api/types";

interface StartCrawlFormProps {
  readonly sites: readonly SiteSummary[];
  readonly action: (previous: ActionResult | null, form: FormData) => Promise<ActionResult>;
  readonly onStarted?: () => void;
  /** Nothing is pre-selected in the console: one careless click must not start a crawl of a live third-party site. */
  readonly defaultSiteId?: string;
}

/** Admin: start a crawl of one configured site, full (from its seeds) or incremental (re-checks known pages too). */
export function StartCrawlForm({ sites, action, onStarted, defaultSiteId }: StartCrawlFormProps) {
  const [result, formAction, pending] = useActionState(action, null);
  const reported = useRef<ActionResult | null>(null);
  useEffect(() => {
    if (result?.ok && reported.current !== result) {
      reported.current = result;
      onStarted?.();
    }
  }, [result, onStarted]);
  const siteError = result && !result.ok ? result.fieldErrors?.siteId : undefined;

  return (
    <form action={formAction} className="grid gap-3">
      <div className="grid gap-3 sm:grid-cols-[minmax(0,1fr)_10rem_auto] sm:items-end">
        {/* min-w-0 and a truncated value: a long site name stays inside its column instead of running under Mode. */}
        <div className="grid min-w-0 gap-1.5">
          <Label htmlFor="start-site">Site</Label>
          <Select name="siteId" {...(defaultSiteId ? { defaultValue: defaultSiteId } : {})}>
            <SelectTrigger id="start-site" className="w-full min-w-0 *:data-[slot=select-value]:block *:data-[slot=select-value]:truncate" {...(siteError ? { "aria-invalid": true, "aria-describedby": "start-site-error" } : {})}>
              <SelectValue placeholder="Choose a site" />
            </SelectTrigger>
            <SelectContent>
              {sites.map((s) => (
                <SelectItem key={s.id} value={s.id}>
                  {s.name} <span className="font-mono text-xs text-muted-foreground">{s.id}</span>
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        <div className="grid min-w-0 gap-1.5">
          <Label htmlFor="start-mode">Mode</Label>
          <Select name="mode" defaultValue="Full">
            <SelectTrigger id="start-mode" className="w-full min-w-0 *:data-[slot=select-value]:block *:data-[slot=select-value]:truncate"><SelectValue /></SelectTrigger>
            <SelectContent>
              <SelectItem value="Full">Full</SelectItem>
              <SelectItem value="Incremental">Incremental</SelectItem>
            </SelectContent>
          </Select>
        </div>
        <Button type="submit" disabled={pending || sites.length === 0} aria-busy={pending}>
          {pending ? "Starting…" : "Start crawl"}
        </Button>
      </div>
      {siteError && <p id="start-site-error" className="text-sm text-destructive">{siteError}</p>}
      {result && (
        <p role={result.ok ? "status" : "alert"} className={result.ok ? "text-sm" : "text-sm text-destructive"}>
          {result.message}
          {result.ok && result.href && (
            <>
              {" "}
              <Link href={result.href as never} className="text-primary underline underline-offset-2">Follow it live</Link>
            </>
          )}
        </p>
      )}
      <p className="text-xs text-muted-foreground">
        Full starts from the site&apos;s seed pages. Incremental also re-checks every page already known, so removed pages
        are noticed; unchanged pages cost the site a 304.
      </p>
    </form>
  );
}
