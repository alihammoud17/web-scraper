import { readFileSync } from "node:fs";
import { test as base, expect, type Page } from "@playwright/test";
import { STATE_FILE, repoEnv, type E2eState } from "./env";
import { GUIDES, guideSeenKey, type GuideKey } from "../src/lib/guides";

const env = repoEnv();

/** Signs in through the real login form (a Server Action) and waits for the dashboard. */
export async function signIn(page: Page, user: "admin" | "viewer") {
  await page.goto("/login");
  await page.getByLabel("Username").fill(user);
  await page.getByLabel("Password").fill(user === "admin" ? env.SEED_ADMIN_PASSWORD! : env.SEED_VIEWER_PASSWORD!);
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Dashboard" })).toBeVisible();
}

/** Marks every page's guide as seen in this browser, so it stays closed (guide.spec.ts tests it without this). */
export const SEEN_GUIDES = Object.keys(GUIDES).map((k) => guideSeenKey(k as GuideKey));
export function markGuidesSeen(keys: string[]) {
  for (const key of keys) localStorage.setItem(key, "1");
}

export const test = base.extend<{ state: E2eState }>({
  page: async ({ page }, provide) => {
    await page.addInitScript(markGuidesSeen, SEEN_GUIDES);
    await provide(page);
  },
  // Playwright's fixture callback is named `use` by convention; it is not React's hook.
  state: async ({}, provide) => provide(JSON.parse(readFileSync(STATE_FILE, "utf8")) as E2eState),
});

export { expect };
export const sessionSecret = () => env.SESSION_SECRET!;
