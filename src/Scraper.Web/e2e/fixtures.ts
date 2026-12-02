import { readFileSync } from "node:fs";
import { test as base, expect, type Page } from "@playwright/test";
import { STATE_FILE, repoEnv, type E2eState } from "./env";

const env = repoEnv();

/** Signs in through the real login form (a Server Action) and waits for the dashboard. */
export async function signIn(page: Page, user: "admin" | "viewer") {
  await page.goto("/login");
  await page.getByLabel("Username").fill(user);
  await page.getByLabel("Password").fill(user === "admin" ? env.SEED_ADMIN_PASSWORD! : env.SEED_VIEWER_PASSWORD!);
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Dashboard" })).toBeVisible();
}

export const test = base.extend<{ state: E2eState }>({
  // Playwright's fixture callback is named `use` by convention; it is not React's hook.
  state: async ({}, provide) => provide(JSON.parse(readFileSync(STATE_FILE, "utf8")) as E2eState),
});

export { expect };
export const sessionSecret = () => env.SESSION_SECRET!;
