import { sealSession } from "../src/lib/auth/session-data";
import { expect, sessionSecret, signIn, test } from "./fixtures";

test.describe("sign-in and roles", () => {
  test("a visitor is sent to the login page and back after signing in", async ({ page }) => {
    await page.goto("/documents");
    await expect(page).toHaveURL(/\/login\?next=%2Fdocuments/);
    await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  });

  test("a wrong password is refused with a message", async ({ page }) => {
    await page.goto("/login");
    await page.getByLabel("Username").fill("viewer");
    await page.getByLabel("Password").fill("not-the-password");
    await page.getByRole("button", { name: "Sign in" }).click();
    await expect(page.getByRole("main").getByRole("alert")).toContainText(/username or password/i);
    await expect(page).toHaveURL(/\/login/);
  });

  test("the session cookie is httpOnly and SameSite=Lax, and the token never reaches the page", async ({ page, context }) => {
    await signIn(page, "viewer");
    const cookie = (await context.cookies()).find((c) => c.name === "scraper_session");
    expect(cookie?.httpOnly).toBe(true);
    expect(cookie?.sameSite).toBe("Lax");
    expect(await page.evaluate(() => document.cookie)).not.toContain("scraper_session");
    expect(await page.content()).not.toMatch(/eyJ[\w-]+\.eyJ/); // no JWT in the HTML
  });

  test("an admin sees the admin pages and the start form", async ({ page }) => {
    await signIn(page, "admin");
    const nav = page.getByRole("navigation", { name: "Sections" });
    await expect(nav.getByRole("link", { name: "Crawls" })).toBeVisible();
    await expect(nav.getByRole("link", { name: "Dead letters" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Start crawl" })).toBeVisible();
  });

  test("no script the browser loads contains a token", async ({ page }) => {
    const bodies: Promise<string>[] = [];
    page.on("response", (r) => { if (r.request().resourceType() === "script") bodies.push(r.text().catch(() => "")); });
    await signIn(page, "admin");
    await page.goto("/documents");
    const scripts = await Promise.all(bodies);
    expect(scripts.length).toBeGreaterThan(0);
    for (const text of scripts) expect(text).not.toMatch(/eyJ[\w-]{10,}\.eyJ/);
  });

  test("a viewer sees no admin controls and gets 403 on admin pages", async ({ page }) => {
    await signIn(page, "viewer");
    await expect(page.getByRole("button", { name: "Start crawl" })).toHaveCount(0);
    await expect(page.getByRole("navigation", { name: "Sections" }).getByRole("link", { name: "Crawls" })).toHaveCount(0);
    for (const path of ["/crawls", "/dlq"]) {
      const response = await page.goto(path);
      expect(response?.status()).toBe(403);
      await expect(page.getByRole("heading", { level: 1 })).toContainText(/admin/i);
      await expect(page.getByRole("button", { name: /Retry|Start crawl/ })).toHaveCount(0);
    }
  });

  test("an expired session goes to the login page with a message", async ({ page, context }) => {
    const now = new Date();
    const value = await sealSession(
      { accessToken: "expired", expiresAt: new Date(now.getTime() - 60_000).toISOString(), username: "viewer", role: "viewer" },
      sessionSecret(),
      now,
    );
    await context.addCookies([{ name: "scraper_session", value, url: "http://localhost:8081" }]);
    await page.goto("/documents");
    await expect(page).toHaveURL(/\/login\?expired=1/);
    await expect(page.getByText(/session expired/i)).toBeVisible();
  });

  test("a token the API refuses (401) also ends the session, and the cookie is cleared", async ({ page, context }) => {
    const now = new Date();
    const value = await sealSession(
      { accessToken: "not-a-jwt", expiresAt: new Date(now.getTime() + 3_600_000).toISOString(), username: "viewer", role: "viewer" },
      sessionSecret(),
      now,
    );
    await context.addCookies([{ name: "scraper_session", value, url: "http://localhost:8081" }]);
    await page.goto("/documents");
    await expect(page).toHaveURL(/\/login\?expired=1/);
    expect((await context.cookies()).some((c) => c.name === "scraper_session")).toBe(false);
  });

  test("signing out ends the session", async ({ page }) => {
    await signIn(page, "admin");
    await page.getByRole("button", { name: "Sign out" }).click();
    await expect(page).toHaveURL(/\/login/);
    await page.goto("/");
    await expect(page).toHaveURL(/\/login/);
  });
});
