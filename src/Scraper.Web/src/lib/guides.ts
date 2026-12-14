/**
 * The in-app guide (P20 part 3): the steps of each page's "How to use this page" card. A step's `target` names the
 * element it points at (`data-guide="…"` on the page); a step whose target isn't on the page (an admin control, for a
 * viewer, or a table with no rows yet) isn't listed. Steps without a target are plain advice.
 */
export interface GuideStep {
  readonly title: string;
  readonly text: string;
  readonly target?: string;
}

export const GUIDES = {
  dashboard: [
    { title: "Check the system", text: "Each dependency, the active workers and the number of waiting tasks. The line refreshes every 5\u00a0s.", target: "dashboard-health" },
    { title: "Watch the autoscaler", text: "Workers are shared by all running crawls; their number follows the waiting tasks. \"Now\" shows what each worker is on.", target: "dashboard-autoscaler" },
    { title: "Follow the latest crawl", text: "The bar fills as tasks succeed. Admins open the crawl for its errors.", target: "dashboard-latest" },
    { title: "Start a crawl", text: "Pick a site and a mode, then select Start crawl. Incremental re-checks known pages and skips the unchanged ones.", target: "dashboard-start" },
    { title: "Retry dead letters", text: "Pages that failed for good. Fix the cause, then retry them here or on the Dead letters page.", target: "dashboard-dead-letters" },
  ],
  crawls: [
    { title: "Filter the list", text: "Pick a site or a status, then select Filter.", target: "crawls-filter" },
    { title: "Open a crawl", text: "Select a crawl to follow it live. Stop ends one that is still running.", target: "crawls-table" },
  ],
  crawl: [
    { title: "Status", text: "Whether the crawl is running, finished or stopped. While it runs, Stop ends it.", target: "crawl-status" },
    { title: "Progress", text: "Tasks by stage, refreshed every 5\u00a0s while the crawl runs.", target: "crawl-progress" },
    { title: "Errors", text: "Tasks that are failing or dead-lettered, with their last error.", target: "crawl-errors" },
  ],
  dlq: [
    { title: "Read the error", text: "Each row is a page that failed for good or ran out of retries, with its last error.", target: "dlq-table" },
    { title: "Retry", text: "Fix the cause, then select Retry and confirm. The page goes back into the queue from attempt 1." },
  ],
  search: [
    { title: "Type words to find", text: "Quotes match a phrase, a minus excludes a word, and or gives either. Pick a site to search only there.", target: "search-form" },
    { title: "Open a result", text: "Titles and headings rank first. Select a title to open the document.", target: "search-results" },
  ],
  documents: [
    { title: "Filter", text: "By site, by status (active or removed) and by the day the content last changed.", target: "documents-filter" },
    { title: "Open a document", text: "Version counts the changes to its content. Select a title to open it.", target: "documents-table" },
  ],
  document: [
    { title: "The content", text: "The current version as structured blocks: headings, paragraphs, lists, tables and code.", target: "document-content" },
    { title: "Where it came from", text: "The original URL, and Raw fetch for the page as it was downloaded.", target: "document-source" },
    { title: "Versions", text: "A new version only when the content changes. Pick two and select Compare to see what changed.", target: "document-versions" },
    { title: "Metrics", text: "Counters such as views, likes and stars. They are kept apart, so they never create a version.", target: "document-metrics" },
  ],
  ask: [
    { title: "Ask a question", text: "About Jenkins or CI/CD, for all sites or one. Select Ask. Up to 5 questions a minute.", target: "ask-form" },
    { title: "Read the status", text: "Grounded: every sentence cites a source. Not verified: some sentence doesn't. Not covered: the sources don't answer it." },
    { title: "Check the sources", text: "Each [n] points to a source below the answer, with its snippet and licence. Answers can be wrong: check them." },
  ],
} as const satisfies Record<string, readonly GuideStep[]>;

export type GuideKey = keyof typeof GUIDES;

/** The browser remembers, per page, that its guide was closed with "Got it". */
export const guideSeenKey = (key: GuideKey) => `guide:seen:${key}`;
