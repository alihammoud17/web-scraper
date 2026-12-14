import { expect, signIn, test } from "./fixtures";

test.describe("dashboard and crawls (admin)", () => {
  test("starts a crawl from the form and follows it on its page", async ({ page }) => {
    await signIn(page, "admin");
    await page.locator("#start-site").click();
    await page.getByRole("option", { name: /versioning demo/ }).click();
    await page.getByRole("button", { name: "Start crawl" }).click();
    await expect(page.locator("form [role=status]")).toContainText(/started/i);

    // The dashboard follows it by polling: the latest crawl becomes this Full crawl and reaches Completed, no reload.
    let loads = 0;
    page.on("load", () => loads++);
    await expect(page.getByRole("main")).toContainText(/Full crawl, started just now/, { timeout: 20_000 });
    await expect(page.getByText("Completed").first()).toBeVisible({ timeout: 30_000 });
    expect(loads).toBe(0);

    await page.goto("/crawls");
    await expect(page.getByRole("heading", { level: 1, name: "Crawls" })).toBeVisible();
    await page.locator("main tbody tr").first().getByRole("link").first().click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText("Crawl of testsite-versions");
  });

  test("select boxes stay inside their columns, even with the longest site chosen", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await signIn(page, "admin");
    await page.locator("#start-site").click();
    const names = await page.getByRole("option").allTextContents();
    await page.getByRole("option", { name: names.reduce((a, n) => (n.length > a.length ? n : a), "") }).click();
    const site = (await page.locator("#start-site").boundingBox())!;
    const mode = (await page.locator("#start-mode").boundingBox())!;
    expect(site.x + site.width).toBeLessThanOrEqual(mode.x);

    await page.goto("/search?q=pipeline");
    const select = page.locator("form[role=search] select");
    const button = page.locator("form[role=search] button[type=submit]");
    await expect(button).toBeVisible();
    const s = (await select.boundingBox())!;
    const b = (await button.boundingBox())!;
    expect(s.x + s.width).toBeLessThanOrEqual(b.x);
  });

  test("the dashboard refreshes itself every 5 s", async ({ page }) => {
    await signIn(page, "admin");
    let polls = 0;
    page.on("request", (r) => { if (r.url().endsWith("/bff/dashboard")) polls++; });
    await page.waitForTimeout(11_000);
    expect(polls).toBeGreaterThanOrEqual(2);
  });

  test("the dashboard shows the running autoscaler", async ({ page }) => {
    await signIn(page, "admin");
    const panel = page.getByRole("region", { name: "Autoscaling" });
    await expect(panel).toBeVisible();
    // Compose starts the autoscaler with the stack; its first poll brings the workers to the minimum.
    await expect(panel.getByTestId("autoscaler-workers")).toContainText(/Workers \d/, { timeout: 20_000 });
    await expect(panel).toContainText(/min \d+, max \d+/); // the limits come from .env (defaults 2 and 4)
    // What the workers are on now: each running crawl's share, then the rest.
    await expect(panel.getByTestId("autoscaler-breakdown")).toContainText(/^Now: .*idle or other jobs \d+$/);
  });

  test("the dead-letter page lists or explains, never fails", async ({ page }) => {
    await signIn(page, "admin");
    await page.goto("/dlq");
    await expect(page.getByRole("heading", { level: 1 })).toContainText(/dead letter/i);
  });
});
