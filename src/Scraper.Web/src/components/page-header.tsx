import type { ReactNode } from "react";
import { PageGuide } from "@/components/guide/page-guide";
import type { GuideKey } from "@/lib/guides";

/** Each page opens with what it is and what it's for; actions sit on the right, with the page's Guide if it has one. */
export function PageHeader({ title, description, actions, guide }: { readonly title: string; readonly description?: ReactNode; readonly actions?: ReactNode; readonly guide?: GuideKey }) {
  const heading = (
    <div className="grid gap-1">
      <h1 className="text-2xl font-semibold tracking-tight text-balance">{title}</h1>
      {description && <p className="max-w-[72ch] text-muted-foreground">{description}</p>}
    </div>
  );
  if (guide) return <PageGuide guide={guide} heading={heading} actions={actions} />;
  return (
    <div className="flex flex-wrap items-end justify-between gap-3 pb-5">
      {heading}
      {actions && <div className="flex items-center gap-2">{actions}</div>}
    </div>
  );
}
