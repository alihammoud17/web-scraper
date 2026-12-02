import { expect, signIn, test } from "./fixtures";

test.describe("search and documents (viewer)", () => {
  test.beforeEach(async ({ page }) => signIn(page, "viewer"));

  test("search finds the versioned page by a word only its newest version has, highlighted", async ({ page, state }) => {
    await page.goto("/search");
    await page.getByRole("searchbox").fill(state.word);
    await page.getByRole("button", { name: "Search" }).click();
    await expect(page).toHaveURL(new RegExp(`q=${state.word}`));
    const hit = page.getByRole("main").getByRole("listitem").filter({ has: page.locator("mark") }).first();
    await expect(hit.locator("mark")).toHaveText(state.word);
    await expect(hit.getByRole("link", { name: /Editable e2e-v-/ })).toBeVisible();
  });

  test("the site filter narrows the results, and the pager moves through them", async ({ page, state }) => {
    await page.goto(`/search?q=${state.pagerWord}&site=jenkins-io`);
    await expect(page.getByText(/Nothing matches/)).toBeVisible();

    await page.goto(`/search?q=${state.pagerWord}&site=testsite-versions`);
    await expect(page.getByRole("main")).toContainText("1–20 of 21 documents");
    await page.getByRole("link", { name: "Next" }).click();
    await expect(page.getByRole("main")).toContainText("21–21 of 21 documents");
    await expect(page.getByRole("main").getByRole("listitem").filter({ has: page.locator("mark") })).toHaveCount(1);
  });

  test("a <script> in crawled text never runs, in the snippet or on the document", async ({ page, state }) => {
    let dialogs = 0;
    page.on("dialog", (d) => { dialogs++; void d.dismiss(); });
    await page.goto(`/search?q=${state.scriptWord}`);
    // PostgreSQL's ts_headline already drops tags from the snippet; the web side would escape any that came through.
    const hit = page.getByRole("main").getByRole("listitem").filter({ hasText: state.scriptWord }).first();
    await expect(hit).toContainText('alert("e2e")');
    expect(await page.locator("main li script").count()).toBe(0);

    // The document itself keeps the text as written, shown as text.
    await hit.getByRole("link", { name: /Editable e2e-s-/ }).click();
    await expect(page.locator("main article")).toContainText('<script>alert("e2e")</script>');
    expect(await page.locator("main article script").count()).toBe(0);
    expect(dialogs).toBe(0);
  });

  test("a document shows its table, highlighted code and versions; compare marks the change", async ({ page, state }) => {
    await page.goto(`/documents/${state.richDocId}`);
    const table = page.locator("main article table");
    await expect(table.locator("caption")).toHaveText("Pipeline options");
    await expect(table.locator("th[scope=col]")).toHaveCount(2);
    await expect(page.locator("main article figure").first()).toContainText("Groovy");
    await expect(page.locator("main article pre .shiki")).toHaveCount(1);

    await page.goto(`/documents/${state.versionedDocId}`);
    await page.getByRole("button", { name: "Compare" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Version 1 → version 2");
    await expect(page.locator("main del, main mark").first()).toBeVisible();
    await expect(page.getByText(state.word).first()).toBeVisible();
  });

  test("a removed page is listed with its badge", async ({ page, state }) => {
    await page.goto("/documents?site=testsite-versions&status=removed");
    const row = page.locator(`main tbody tr:has(a[href="/documents/${state.removedDocId}"])`);
    await expect(row.getByText("Removed")).toBeVisible();
  });

  // The document page has a loading skeleton, so its response is already streaming (status 200) when the API's 404
  // arrives; Next.js then swaps in the not-found view. An address no route matches still answers 404.
  test("an unknown document shows the not-found view inside the console", async ({ page }) => {
    await page.goto("/documents/00000000-0000-0000-0000-000000000000");
    await expect(page.getByRole("navigation", { name: "Sections" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Nothing here" })).toBeVisible();
  });

  test("an address no route matches answers 404", async ({ page }) => {
    const response = await page.goto("/no-such-page");
    expect(response?.status()).toBe(404);
    await expect(page.getByRole("heading", { name: "Nothing here" })).toBeVisible();
  });

  test("the theme switch persists across pages", async ({ page }) => {
    await page.getByRole("button", { name: "Colour theme" }).click();
    await page.getByRole("menuitemradio", { name: "Dark" }).click();
    await expect(page.locator("html")).toHaveClass(/dark/);
    await page.goto("/documents");
    await expect(page.locator("html")).toHaveClass(/dark/);
  });
});
