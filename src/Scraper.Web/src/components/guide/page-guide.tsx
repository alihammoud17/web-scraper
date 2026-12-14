"use client";

import { CircleHelp } from "lucide-react";
import { useEffect, useId, useState, useSyncExternalStore, type ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import { GUIDES, guideSeenKey, type GuideKey, type GuideStep } from "@/lib/guides";

// The targets on the page, as one sorted string (a stable snapshot), followed as the page changes (polling, answers).
function subscribeTargets(onChange: () => void) {
  const observer = new MutationObserver(onChange);
  observer.observe(document.body, { childList: true, subtree: true, attributeFilter: ["data-guide"] });
  return () => observer.disconnect();
}
const targetsOnPage = () => Array.from(document.querySelectorAll("[data-guide]"), (e) => e.getAttribute("data-guide")).sort().join(" ");
const noSubscription = () => () => {};

/**
 * A page's header row with a Guide button, and the "How to use this page" card under it: numbered steps, each with
 * "Show me", which scrolls to its element and outlines it. On a phone the card lists the step titles only: tapping one
 * opens its text and outlines its element (one tap for both), so the page stays in view. The card opens by itself
 * until it is closed with "Got it", which the browser keeps per page. The server renders it closed (it can't read localStorage), so nothing mismatches.
 */
export function PageGuide({ guide, heading, actions }: { readonly guide: GuideKey; readonly heading?: ReactNode; readonly actions?: ReactNode }) {
  const seen = useSyncExternalStore(noSubscription, () => localStorage.getItem(guideSeenKey(guide)) !== null, () => true);
  const targets = useSyncExternalStore(subscribeTargets, targetsOnPage, () => "");
  const [toggled, setToggled] = useState<boolean | null>(null);
  // The step being shown (its title): outlined on every screen, and opened on a phone.
  const [active, setActive] = useState<string | null>(null);
  const cardId = useId();
  const open = toggled ?? !seen;
  const present = new Set(targets.split(" "));
  const all: readonly GuideStep[] = GUIDES[guide];
  const steps = all.filter((s) => s.target === undefined || present.has(s.target));

  const activeTarget = all.find((s) => s.title === active)?.target;
  useEffect(() => {
    const el = open && activeTarget ? document.querySelector<HTMLElement>(`[data-guide="${activeTarget}"]`) : null;
    if (!el) return;
    el.setAttribute("data-guide-active", "");
    el.scrollIntoView({ block: "center", behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth" });
    return () => el.removeAttribute("data-guide-active");
  }, [open, activeTarget]);

  const close = () => {
    localStorage.setItem(guideSeenKey(guide), "1");
    setToggled(false);
    setActive(null);
  };

  return (
    <>
      <div className={heading ? "flex flex-wrap items-end justify-between gap-3 pb-5" : "flex"}>
        {heading}
        <div className="ml-auto flex items-center gap-2">
          {actions}
          <Button variant="outline" size="sm" aria-expanded={open} aria-controls={cardId} onClick={() => (open ? close() : setToggled(true))}>
            <CircleHelp aria-hidden />
            Guide
          </Button>
        </div>
      </div>
      {open && (
        <section id={cardId} aria-label="How to use this page" className={`${heading ? "mb-6 " : ""}grid gap-3 rounded-md border border-primary/30 bg-accent/60 p-4`}>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="font-semibold">How to use this page</h2>
            <Button size="sm" onClick={close}>Got it</Button>
          </div>
          <ol className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {steps.map((step, i) => (
              <li key={step.title} className="grid grid-cols-[1.5rem_minmax(0,1fr)] gap-2 text-sm">
                <span aria-hidden className="grid size-6 place-items-center rounded-full bg-primary text-xs font-semibold text-primary-foreground">{i + 1}</span>
                <div className="grid content-start gap-0.5">
                  {/* Phone: the title is the control. Wider screens: a plain title, the text, and Show me. */}
                  <button
                    type="button"
                    className="justify-self-start text-left font-medium text-primary underline-offset-2 hover:underline sm:hidden"
                    aria-expanded={active === step.title}
                    aria-controls={`${cardId}-${i}`}
                    onClick={() => setActive(active === step.title ? null : step.title)}
                  >
                    {step.title}
                  </button>
                  <p className="hidden font-medium sm:block">{step.title}</p>
                  <p id={`${cardId}-${i}`} className={cn("text-muted-foreground", active !== step.title && "hidden sm:block")}>{step.text}</p>
                  {step.target && (
                    <button
                      type="button"
                      className="hidden justify-self-start text-primary underline-offset-2 hover:underline sm:inline"
                      aria-label={`Show me: ${step.title}`}
                      aria-pressed={active === step.title}
                      onClick={() => setActive(step.title)}
                    >
                      Show me
                    </button>
                  )}
                </div>
              </li>
            ))}
          </ol>
        </section>
      )}
    </>
  );
}
