import { test } from "@playwright/test";
import { Shot } from "./kit";

/** Browser shots of the Phase 2 video (docs/report/video-script-phase-2.md), in the order scripts/video/phase-2.json plays them. */
const VIDEO = "phase-2";
const REPO = "https://github.com/alihammoud17/web-scraper";

/** Asks on the Ask page, as a viewer would, and waits for the answer (or the refusal). */
async function ask(shot: Shot, question: string) {
  const page = shot.page;
  await shot.type(page.getByRole("textbox", { name: "Question" }), question);
  await shot.click(page.getByRole("button", { name: "Ask", exact: true }));
  await page.getByRole("region", { name: "Answer" }).waitFor({ timeout: 90_000 });
  await shot.hold(1);
}

/** Opens the Ask page as the viewer; `guide`: its guide opens by itself (a first visit). */
async function askPage(browser: Parameters<typeof Shot.open>[0], name: string, guide = false) {
  const shot = await Shot.open(browser, VIDEO, name, guide ? ["ask"] : []);
  await shot.signIn("viewer");
  await shot.click(shot.page.getByRole("navigation", { name: "Sections" }).getByRole("link", { name: "Ask" }));
  await shot.page.getByRole("heading", { level: 1, name: "Ask" }).waitFor();
  return shot;
}

const sources = (shot: Shot) => shot.page.getByRole("region", { name: "Sources" }).getByRole("listitem");

test("p2-intro", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p2-intro");
  const page = shot.page;
  await page.goto(REPO);
  shot.say("Phase 1 built a polite, distributed crawler for three sites");
  await shot.point(page.locator("article").getByRole("link", { name: "watch or download" }));
  await shot.hold(5);
  const sites = page.locator("xpath=//h2[normalize-space()='Target sites']/following::table[1]");
  await sites.scrollIntoViewIfNeeded();
  await shot.point(sites);
  await shot.caption("Phase 2 answers questions over what it stored", 4.5);
  await shot.caption("Plain RAG with citations; no Part C (ADR 0019)", 4.5);
  await shot.close();
});

test("p2-ask-s6", async ({ browser }) => {
  const shot = await askPage(browser, "p2-ask-s6", true);
  const page = shot.page;
  const guide = page.getByRole("region", { name: "How to use this page" });
  shot.say("The page's guide points at the question box");
  await shot.click(guide.getByRole("button", { name: "Show me: Ask a question" }));
  await shot.hold(3);
  await shot.click(guide.getByRole("button", { name: "Got it" }));
  shot.say("The answer uses at most six excerpts, from licensed documents only");
  await ask(shot, "After how long without a ping reply does Jenkins consider an agent connection lost?");
  await shot.hold(3);
  await shot.caption("One chat call to Claude Haiku 5.5, with no tools", 4.5);
  shot.say("The server checks every [n] citation");
  await shot.point(page.getByRole("region", { name: "Answer" }).getByRole("link").first());
  await shot.hold(4);
  shot.say("Grounded: every sentence cites an excerpt");
  await shot.point(page.getByRole("region", { name: "Answer" }).getByText(/^Grounded$/));
  await shot.hold(4);
  shot.say("URL, title and licence come from the database, never from the model");
  await shot.point(sources(shot).first());
  await shot.hold(5.5);
  await shot.close();
});

test("p2-ask-m1", async ({ browser }) => {
  const shot = await askPage(browser, "p2-ask-m1");
  shot.say("The answer needs both jenkins.io and Artifact Hub");
  await ask(shot, "How do I keep the Maven local repository between builds in a Jenkins Docker pipeline, and how does the Tekton maven task on Artifact Hub keep it?");
  await shot.hold(3);
  shot.say("The two sites have different licences, and each citation carries its own");
  await shot.point(sources(shot).first());
  await shot.hold(3);
  await shot.point(sources(shot).filter({ hasText: "Artifact Hub" }).first());
  await shot.hold(3.5);
  await shot.caption("When all six excerpts come from one site, the sixth gives way…", 4.5);
  await shot.caption("…to the best relevant chunk from another site", 4);
  await shot.close();
});

test("p2-ask-h2", async ({ browser }) => {
  const shot = await askPage(browser, "p2-ask-h2");
  const page = shot.page;
  shot.say("Two hops: the answer joins a blog post and the Java support policy");
  await ask(shot, "Can I install the Batch Control plugin on a controller that runs on Java 17?");
  await shot.hold(3);
  shot.say("No: the plugin needs Java 21 or 25. Correct, but not verified");
  await shot.point(page.getByRole("region", { name: "Answer" }).getByText(/^(Not verified|Grounded)$/));
  await shot.hold(5);
  await shot.caption("The status is checked sentence by sentence: one cites nothing", 5);
  await shot.caption("The status is mechanical, so anyone can check it", 4);
  await shot.caption("Multi-hop is the weakest category: Recall@5 0.69", 4);
  await shot.close();
});

test("p2-ask-u1", async ({ browser }) => {
  const shot = await askPage(browser, "p2-ask-u1");
  shot.say("On-topic, but not in the sources: the model says so");
  // U2 of the evaluation: U1 (DirectoryBrowserSupport.CSP) became answerable when the 2026-12-15 crawl stored the
  // system-properties page.
  await ask(shot, "How do I configure Tekton Chains to sign images with a cloud KMS key?");
  await shot.hold(5);
  await shot.close();
});

test("p2-eval", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p2-eval");
  const page = shot.page;
  await page.goto(`${REPO}/blob/main/eval/results/comparison.md`);
  const tables = page.locator("article table");
  await shot.point(tables.first());
  await shot.caption("30 questions, each checked against its stored page, and 8 safety checks", 5.5);
  await shot.caption("Graded by hand: Claude drafted the grades, and every row was checked", 5.5);
  shot.say("Claude Haiku: 22 of 26 correct, no unsupported claim");
  await shot.point(tables.first().locator("tbody tr").nth(0));
  await shot.hold(4.5);
  shot.say("Local qwen3.5:4b: 21 correct, but 5 unsupported claims, and 3× slower");
  await shot.point(tables.first().locator("tbody tr").nth(1));
  await shot.hold(5.5);
  await shot.caption("Safety: 8 of 8 for both models", 3.5);
  shot.say("Heading chunks beat sentence windows in every category but listing");
  await shot.point(tables.nth(1));
  await shot.hold(5.5);
  await shot.close();
});

test("p2-wrap", async ({ browser }) => {
  const shot = await Shot.open(browser, VIDEO, "p2-wrap");
  const page = shot.page;
  await page.goto(`${REPO}/blob/main/data/dump/README.md`);
  await shot.caption("The database dump leaves out what can't be published", 4.5);
  await shot.scroll(400);
  await shot.caption("Forum text, raw pages, password hashes. Its checksum is in the repo", 5.5);
  await page.goto(`${REPO}/tree/main/eval/results/2026-12-12-haiku`);
  await shot.caption("Every evaluation answer and grade is in eval/results/", 5);
  await shot.close();
});
