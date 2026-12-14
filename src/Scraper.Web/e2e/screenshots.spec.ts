import { mkdirSync } from "node:fs";
import { resolve } from "node:path";
import { SEEN_GUIDES, expect, markGuidesSeen, signIn, test } from "./fixtures";

/**
 * The view screenshots for the README and the report (docs/screenshots), in light and dark at 1440 and 390 px. Run on
 * demand: SCREENSHOTS=1 pnpm e2e screenshots. Each page is also checked for horizontal overflow on the phone width.
 */
const out = resolve(__dirname, "../../../docs/screenshots");
test.skip(!process.env.SCREENSHOTS, "set SCREENSHOTS=1 to write the screenshots");

for (const scheme of ["light", "dark"] as const) {
  for (const width of [1440, 390]) {
    test(`views in ${scheme} at ${width} px`, async ({ browser, state }) => {
      mkdirSync(out, { recursive: true });
      const context = await browser.newContext({ viewport: { width, height: width === 390 ? 844 : 900 }, colorScheme: scheme });
      const page = await context.newPage();
      await page.goto("/login");
      await page.screenshot({ path: `${out}/login-${scheme}-${width}.png` });
      await signIn(page, "admin");
      // A fresh browser: the dashboard's guide opens by itself. Then every guide is marked seen for the other views.
      await expect(page.getByRole("region", { name: "How to use this page" })).toBeVisible();
      await page.waitForLoadState("networkidle");
      await page.screenshot({ path: `${out}/guide-${scheme}-${width}.png`, fullPage: true });
      await context.addInitScript(markGuidesSeen, SEEN_GUIDES);
      const views: [string, string][] = [
        ["dashboard", "/"],
        ["crawls", "/crawls"],
        ["search", `/search?q=pipeline`],
        ["documents", "/documents"],
        ["document", `/documents/${state.richDocId}`],
        ["compare", `/documents/${state.versionedDocId}/compare`],
        ["dlq", "/dlq"],
      ];
      for (const [name, path] of views) {
        await page.goto(path);
        await page.waitForLoadState("networkidle");
        if (width === 390) expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), `${name} overflows`).toBe(true);
        await page.screenshot({ path: `${out}/${name}-${scheme}-${width}.png`, fullPage: true });
      }
      await context.close();
    });
  }
}
