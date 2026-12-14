import type { Page } from "@playwright/test";
import { expect, signIn, test } from "./fixtures";

/**
 * The in-app guide, in a fresh browser (the other specs mark the guides as seen): it opens by itself on a page's
 * first visit, every "Show me" outlines an element that is on the page, "Got it" survives a reload, and the Guide
 * button opens it again. Admin controls are left out for a viewer.
 */
async function checkGuide(page: Page, path: string, heading: string | RegExp) {
  await page.goto(path);
  await expect(page.getByRole("heading", { level: 1 })).toContainText(heading);
  const card = page.getByRole("region", { name: "How to use this page" });
  await expect(card).toBeVisible();
  const showMe = card.getByRole("button", { name: /^Show me: / });
  for (let i = 0; i < (await showMe.count()); i++) {
    await showMe.nth(i).click();
    await expect(page.locator("[data-guide-active]")).toHaveCount(1);
    await expect(page.locator("[data-guide-active]")).toBeInViewport();
  }
  return card;
}

const stepTitles = (page: Page) => page.getByRole("region", { name: "How to use this page" }).locator("li p.font-medium").allTextContents();

test("admin: every page's guide opens, points at its elements, and remembers Got it", async ({ browser, state }) => {
  const page = await (await browser.newContext()).newPage();
  await signIn(page, "admin");
  await checkGuide(page, "/", "Dashboard");
  expect(await stepTitles(page)).toEqual(["Check the system", "Watch the autoscaler", "Follow the latest crawl", "Start a crawl", "Retry dead letters"]);

  await checkGuide(page, "/crawls", "Crawls");
  const crawl = await page.locator("main tbody tr").first().getByRole("link").first().getAttribute("href");
  await checkGuide(page, crawl!, "Crawl of");
  await checkGuide(page, "/dlq", "Dead letters");
  await checkGuide(page, "/search?q=pipeline", "Search");
  await checkGuide(page, "/documents", "Documents");
  await checkGuide(page, `/documents/${state.richDocId}`, /./);
  expect(await stepTitles(page)).toEqual(["The content", "Where it came from", "Versions", "Metrics"]);
  await checkGuide(page, "/ask", "Ask");

  const card = page.getByRole("region", { name: "How to use this page" });
  await card.getByRole("button", { name: "Got it" }).click();
  await expect(card).toBeHidden();
  await page.reload();
  await expect(page.getByRole("heading", { level: 1, name: "Ask" })).toBeVisible();
  await expect(card).toBeHidden();
  await page.getByRole("button", { name: "Guide" }).click();
  await expect(card).toBeVisible();
});

test("viewer: the dashboard's guide leaves out the admin controls", async ({ browser }) => {
  const page = await (await browser.newContext()).newPage();
  await signIn(page, "viewer");
  await checkGuide(page, "/", "Dashboard");
  expect(await stepTitles(page)).toEqual(["Check the system", "Watch the autoscaler", "Follow the latest crawl"]);
  await checkGuide(page, "/search?q=pipeline", "Search");
  await checkGuide(page, "/ask", "Ask");
});

test("phone: the card lists titles; tapping one opens its text and outlines its element", async ({ browser }) => {
  const page = await (await browser.newContext({ viewport: { width: 390, height: 844 } })).newPage();
  await signIn(page, "admin");
  const card = page.getByRole("region", { name: "How to use this page" });
  await expect(card).toBeVisible();
  const text = card.getByText("Pick a site and a mode");
  await expect(text).toBeHidden();
  await expect(card.getByRole("button", { name: /^Show me: / })).toHaveCount(0); // hidden on a phone, out of the tree
  await card.getByRole("button", { name: "Start a crawl" }).click();
  await expect(text).toBeVisible();
  await expect(page.locator('[data-guide="dashboard-start"]')).toHaveAttribute("data-guide-active", "");
  await expect(page.locator("[data-guide-active]")).toBeInViewport();
});
