import { expect, signIn, test } from "./fixtures";

test.describe("ask (viewer)", () => {
  test.beforeEach(async ({ page }) => signIn(page, "viewer"));

  // TestSite's pages are far from this question (distance about 0.54, the gate is 0.33), so the worker refuses before any
  // chat call: free and the same every run.
  test("a question the sources don't cover shows the not-covered state, the AI notice and no source links", async ({ page }) => {
    await page.getByRole("link", { name: "Ask" }).first().click();
    await expect(page.getByRole("heading", { level: 1, name: "Ask" })).toBeVisible();
    await expect(page.getByText("Answers are AI-generated and may be wrong")).toBeVisible();

    await page.getByRole("textbox", { name: "Question" }).fill("What is the best pizza topping in Naples?");
    await page.getByRole("combobox", { name: "Site" }).selectOption("testsite-versions");
    await page.getByRole("button", { name: "Ask" }).click();

    const answer = page.getByRole("region", { name: "Answer" });
    await expect(answer.getByRole("heading", { name: "Not covered by the sources" })).toBeVisible({ timeout: 45_000 });
    await expect(page.getByRole("textbox", { name: "Question" })).toHaveValue("What is the best pizza topping in Naples?");
    await expect(page.getByRole("combobox", { name: "Site" })).toHaveValue("testsite-versions");
    await expect(page.getByRole("heading", { name: "Sources", exact: true })).toHaveCount(0);
    await expect(answer.getByRole("link")).toHaveCount(0);
  });
});
