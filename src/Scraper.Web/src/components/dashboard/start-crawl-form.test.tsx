// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { ActionResult } from "@/app/(console)/actions";
import { StartCrawlForm } from "./start-crawl-form";

afterEach(cleanup);

const sites = [
  { id: "jenkins-io", name: "jenkins.io", baseUrl: "https://www.jenkins.io/", fetchMode: "Http", requestsPerSecond: 1, maxDepth: 2, maxPages: 300 },
  { id: "testsite", name: "Test site", baseUrl: "http://testsite:8080/", fetchMode: "Http", requestsPerSecond: 5, maxDepth: 3, maxPages: 100 },
];

async function submit() {
  await act(async () => {
    fireEvent.click(screen.getByRole("button", { name: "Start crawl" }));
  });
}

describe("StartCrawlForm", () => {
  it("sends the chosen site and mode, then links to the new crawl and tells the dashboard", async () => {
    const action = vi.fn(async (): Promise<ActionResult> => ({ ok: true, message: "Started a full crawl of jenkins-io with 1 seed.", href: "/crawls/42" }));
    const onStarted = vi.fn();
    render(<StartCrawlForm sites={sites} action={action} onStarted={onStarted} defaultSiteId="jenkins-io" />);

    await submit();

    const sent = action.mock.calls[0] as unknown as [unknown, FormData];
    expect([sent[1].get("siteId"), sent[1].get("mode")]).toEqual(["jenkins-io", "Full"]);
    expect(screen.getByRole("status").textContent).toContain("Started a full crawl of jenkins-io");
    expect(screen.getByRole("link", { name: "Follow it live" }).getAttribute("href")).toBe("/crawls/42");
    expect(onStarted).toHaveBeenCalledTimes(1);
  });

  it("shows the API's refusal as an alert", async () => {
    const action = vi.fn(async (): Promise<ActionResult> => ({ ok: false, message: 'There is no site "x".' }));
    render(<StartCrawlForm sites={sites} action={action} />);

    await submit();

    expect(screen.getByRole("alert").textContent).toBe('There is no site "x".');
  });

  it("pre-selects no site, so the action receives an empty choice and its field error is shown", async () => {
    const action = vi.fn(async (_p: ActionResult | null, form: FormData): Promise<ActionResult> =>
      form.get("siteId") ? { ok: true, message: "?" } : { ok: false, message: "Choose a site to crawl.", fieldErrors: { siteId: "Choose a site." } });
    render(<StartCrawlForm sites={sites} action={action} />);

    expect(screen.getByRole("combobox", { name: "Site" }).textContent).toBe("Choose a site");
    await submit();

    expect(screen.getByRole("alert").textContent).toBe("Choose a site to crawl.");
    expect(screen.getByText("Choose a site.").id).toBe("start-site-error");
  });

  it("can't start a crawl when there are no sites", () => {
    render(<StartCrawlForm sites={[]} action={vi.fn()} />);
    expect(screen.getByRole("button", { name: "Start crawl" })).toHaveProperty("disabled", true);
  });
});
