import Link from "next/link";

/** The console's name; the mark is a small site tree: a seed page and the pages a crawl finds below it. */
export function Brand() {
  return (
    <Link href="/" className="flex items-center gap-2 rounded-sm px-3 py-1 text-chrome-foreground focus-visible:outline-chrome-foreground">
      <svg viewBox="0 0 20 20" className="size-5" aria-hidden>
        <rect x="2.5" y="2.5" width="6" height="4" rx="1" fill="currentColor" />
        <path d="M5.5 6.5v10M5.5 10h5M5.5 16.5h5" stroke="currentColor" strokeWidth="1.4" fill="none" opacity=".75" />
        <rect x="11" y="8" width="6.5" height="4" rx="1" fill="currentColor" opacity=".75" />
        <rect x="11" y="14.5" width="6.5" height="4" rx="1" fill="currentColor" opacity=".75" />
      </svg>
      <span className="condensed text-lg font-semibold leading-tight">Scraper console</span>
    </Link>
  );
}
