import { execFileSync } from "node:child_process";
import { resolve } from "node:path";
import { test } from "@playwright/test";
import { Shot } from "./kit";

/** Browser shots of the Phase 1 video (docs/report/video-script.md), in the order scripts/video/phase-1.json plays them. */
const VIDEO = "phase-1";
const REPO = "https://github.com/alihammoud17/web-scraper";

/** One value (or "|"-separated row) from the stack's database: the captions state the numbers of this recording. */
function sql(query: string): string {
  return execFileSync("docker", ["compose", "exec", "-T", "postgres", "psql", "-U", "scraper", "-d", "scraper", "-tAc", query],
    { cwd: resolve(__dirname, "../../.."), encoding: "utf8" }).trim();
}

/** Starts a crawl from the dashboard's form, as an admin would. */
async function startCrawl(shot: Shot, site: RegExp, mode: "Full" | "Incremental") {
  const form = shot.page.locator("[data-guide=dashboard-start]");
  await shot.click(form.getByRole("combobox").first());
  await shot.click(shot.page.getByRole("option", { name: site }));
  await shot.click(form.getByRole("combobox").nth(1));
  await shot.click(shot.page.getByRole("option", { name: mode, exact: true }));
  await shot.click(form.getByRole("button", { name: "Start crawl" }));
  await shot.hold(1.5);
}

/** Opens the newest crawl of a site from the Crawls page. */
async function openCrawl(shot: Shot, site: string) {
  await shot.page.goto(`/crawls?site=${site}`);
  await shot.click(shot.page.locator("main tbody tr").first().getByRole("link").first());
  await shot.page.getByRole("heading", { level: 1 }).filter({ hasText: `Crawl of ${site}` }).waitFor();
}

test("p1-intro", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-intro");
  const page = shot.page;
  await page.goto(REPO);
  await shot.caption("A distributed crawler for Jenkins and CI/CD content, in .NET 10", 5);
  const sites = page.locator("xpath=//h2[normalize-space()='Target sites']/following::table[1]");
  await sites.scrollIntoViewIfNeeded();
  await shot.hold(0.5);
  const rows = sites.locator("tbody tr");
  shot.say("Site A: jenkins.io, mostly static HTML");
  await shot.point(rows.nth(0));
  await shot.hold(4.5);
  shot.say("Site B: Artifact Hub, rendered in headless Chromium");
  await shot.point(rows.nth(1));
  await shot.hold(4.5);
  shot.say("Site C: the Jenkins forum, paginated, 500+ pages");
  await shot.point(rows.nth(2));
  await shot.hold(4.5);
  await page.goto(`${REPO}/actions/workflows/ci.yml?query=branch%3Amain`);
  shot.say("Every change to main went through a pull request and this CI");
  await shot.point(page.locator("a[href*='/actions/runs/']:visible").first());
  await shot.hold(4.5);
  await shot.caption("Next: start-up, crawls and scaling, four failures, versions, the UI", 5);
  await shot.close();
});

test("p1-crawls", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-crawls");
  const page = shot.page;
  await shot.signIn("admin");
  shot.say("As admin: jenkins-io and artifacthub (Full), the forum (Incremental)");
  await startCrawl(shot, /^jenkins\.io jenkins-io$/, "Full");
  await startCrawl(shot, /^Artifact Hub artifacthub$/, "Full");
  await startCrawl(shot, /^Jenkins community forum jenkins-community$/, "Incremental");
  const panel = page.getByRole("region", { name: "Autoscaling" });
  await shot.point(panel.getByTestId("autoscaler-workers"));
  await shot.speedUp(4, "the queue fills", async () => {
    await panel.getByTestId("autoscaler-workers").filter({ hasText: /^Workers 4$/ }).waitFor({ timeout: 600_000 });
  });
  await shot.caption("The autoscaler took the workers from 2 to 4", 4);
  await shot.point(panel.getByTestId("autoscaler-breakdown"));
  await shot.caption("Workers are shared by all running crawls; Now shows what each is on", 5.5);
  await shot.caption("Workers are stateless, so scaling is one docker compose command", 5);

  await openCrawl(shot, "artifacthub");
  await shot.caption("Each site has its own rate limit: jenkins.io 1, the forum 0.5, Artifact Hub 0.2 requests a second", 7);
  await shot.caption("The limit is a Redis token bucket shared by every worker", 5);
  await shot.caption("More workers never mean more load on a site", 4.5);
  await shot.caption("Artifact Hub is rendered in Chromium: one navigation costs one token", 5.5);
  await openCrawl(shot, "jenkins-community");
  await shot.caption("The forum crawl is incremental: it asks with If-None-Match", 5);
  await shot.caption("Unchanged topics answer 304 Not Modified", 4);
  await shot.caption("These crawls take up to 45 minutes together; we come back to them", 5);
  await shot.close();
});

test("p1-dlq-ui", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-dlq-ui");
  const page = shot.page;
  await shot.signIn("admin");
  await page.goto("/dlq");
  shot.say("The Dead letters page: each failed page, its last error and its attempts");
  await shot.point(page.locator("main tbody tr").first());
  await shot.hold(5);
  await shot.caption("Retry re-queues one from attempt 1, as the demo did through the API", 5.5);
  await shot.close();
});

test("p1-versions-forum", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-versions-forum");
  const page = shot.page;
  const job = sql("select id from crawl_jobs where site_id = 'jenkins-community' order by requested_at desc limit 1");
  const [notModified, fetched] = sql(`select count(*) filter (where f.status_code = 304), count(*) from page_fetches f
    join crawl_tasks t on t.id = f.crawl_task_id where t.crawl_job_id = '${job}'`).split("|");
  const changed = sql(`select d.id from documents d join pages p on p.id = d.page_id join document_versions v
    on v.id = d.current_version_id where p.site_id = 'jenkins-community' and v.version_number > 1
    order by v.captured_at desc limit 1`);
  await shot.signIn("admin");
  await page.goto(`/crawls/${job}`);
  await page.locator("[data-guide=crawl-progress]").waitFor();
  await shot.caption("The forum crawl from earlier has finished", 4);
  shot.say(`This crawl: ${notModified} of ${fetched} forum pages answered 304 Not Modified`);
  await shot.point(page.locator("[data-guide=crawl-progress]"));
  await shot.hold(5.5);
  await shot.caption("A version is a hash of the cleaned content, never of the raw HTML", 5.5);
  if (changed) {
    // Forum posts state no licence: the topic is shown briefly, URL visible, never scrolled through.
    await page.goto(`/documents/${changed}`);
    await page.locator("[data-guide=document-versions]").waitFor();
    shot.say("A topic with new replies became a new version");
    await shot.point(page.locator("[data-guide=document-versions]"));
    await shot.hold(4.5);
    shot.say("Likes, views and replies are metrics snapshots, outside the hash");
    await shot.point(page.locator("[data-guide=document-metrics]"));
    await shot.hold(5.5);
  }
  await shot.caption("So a re-crawl never creates a fake version", 4);
  await shot.close();
});

test("p1-compare", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-compare");
  const page = shot.page;
  const doc = sql(`select d.id from documents d join pages p on p.id = d.page_id join document_versions v
    on v.document_id = d.id where p.site_id = 'testsite-versions' group by d.id having count(*) = 3
    order by max(v.captured_at) desc limit 1`);
  await shot.signIn("admin");
  await page.goto(`/documents/${doc}`);
  await page.locator("[data-guide=document-versions]").waitFor();
  shot.say("The demo's page: three versions, all kept");
  await shot.point(page.locator("[data-guide=document-versions]"));
  await shot.hold(4);
  shot.say("Compare shows what changed from version 2 to version 3");
  await shot.click(page.getByRole("button", { name: "Compare" }));
  await page.getByRole("heading", { level: 1, name: "Version 2 → version 3" }).waitFor();
  await shot.hold(5);
  await shot.close();
});

test("p1-ui", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-ui", ["dashboard"]);
  const page = shot.page;

  await shot.signIn("viewer");
  const guide = page.getByRole("region", { name: "How to use this page" });
  await shot.caption("On a first visit, each page's guide shows where to click", 4);
  await shot.click(guide.getByRole("button", { name: "Show me: Watch the autoscaler" }));
  await shot.hold(2.5);
  await shot.click(guide.getByRole("button", { name: "Got it" }));

  shot.say("Signed in as viewer: no Crawls or Dead letters menu");
  await shot.point(page.getByRole("navigation", { name: "Sections" }));
  await shot.hold(4);
  await page.goto("/crawls");
  await shot.caption("Opening /crawls directly is refused: HTTP 403, the page is for admins", 5);
  await shot.caption("Roles come from the JWT: viewers read; admins start, stop and retry", 5);
  await shot.caption("The UI's server keeps the API token in an encrypted, HTTP-only cookie", 5);
  await shot.caption("The browser never sees the token", 3.5);

  await page.goto("/search");
  shot.say("Search: PostgreSQL full-text search, titles and headings weighted");
  await shot.type(page.getByRole("searchbox"), "withCredentials");
  await page.locator("select[name=site]").selectOption("jenkins-io");
  await shot.click(page.getByRole("button", { name: "Search" }));
  await page.getByRole("link", { name: "Using a Jenkinsfile" }).waitFor();
  await shot.hold(3);
  await shot.click(page.getByRole("link", { name: "Using a Jenkinsfile" }));
  await page.getByRole("heading", { level: 1, name: "Using a Jenkinsfile" }).waitFor();
  await shot.hold(1);

  shot.say("Documents are stored as blocks: tables stay tables, code stays code");
  await shot.point(page.locator("main pre").first());
  await shot.hold(3);
  await shot.point(page.locator("main table").first());
  await shot.hold(3);
  await shot.caption("That structure is what Phase 2's RAG needs", 3.5);
  await page.evaluate(() => window.scrollTo({ top: 0, behavior: "smooth" }));
  await shot.hold(1);
  shot.say("Raw fetch shows the page exactly as it was downloaded");
  await shot.click(page.getByRole("link", { name: "Raw fetch" }));
  await page.waitForLoadState("networkidle");
  await shot.hold(4);
  await shot.close();
});

test("p1-stop", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-stop");
  const page = shot.page;
  await shot.signIn("admin");
  shot.say("As admin: Stop a running crawl");
  await startCrawl(shot, /^Scraper Test Site testsite$/, "Full");
  await shot.click(page.locator("[data-guide=dashboard-latest]").getByRole("link").first());
  await page.getByRole("heading", { level: 1 }).filter({ hasText: "Crawl of testsite" }).waitFor();
  await shot.hold(2);
  await shot.click(page.getByRole("button", { name: "Stop", exact: true }));
  await shot.click(page.getByRole("button", { name: "Stop crawl" }));
  await page.getByText("Cancelled").first().waitFor({ timeout: 20_000 });
  await shot.hold(3);
  await shot.close();
});

test("p1-autoscale-panel", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p1-autoscale-panel");
  const page = shot.page;
  await shot.signIn("admin");
  const workers = page.getByRole("region", { name: "Autoscaling" }).getByTestId("autoscaler-workers");
  await shot.point(workers);
  await shot.caption("Every 5 s the autoscaler reads the waiting tasks and scales the workers", 5.5);
  await shot.speedUp(4, "a 585-page crawl fills the queue", async () => {
    // The panel may still show an earlier count: the demo first sets 2 workers, then its crawl brings them to 4.
    await workers.filter({ hasText: /^Workers 2$/ }).waitFor({ timeout: 600_000 });
    await workers.filter({ hasText: /^Workers 4$/ }).waitFor({ timeout: 600_000 });
  });
  await shot.caption("It adds workers at once…", 3);
  await shot.speedUp(4, "the queue drains", async () => {
    // Part 1's own scale-in ("lower for …"), not part 2's forced one ("above the maximum").
    const newest = page.getByRole("list", { name: "Recent scaling decisions, newest first" }).getByRole("listitem").first();
    await newest.filter({ hasText: /→ 2.*lower for/ }).waitFor({ timeout: 600_000 });
  });
  await shot.caption("…and removes them only once the queue has stayed low", 4.5);
  await shot.caption("On the live sites, the rate limits are the cap, not the workers", 5);
  await shot.close();
});
