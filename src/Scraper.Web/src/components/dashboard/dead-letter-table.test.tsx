// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { DeadLetter } from "@/lib/api/types";
import { DeadLetterTable } from "./dead-letter-table";

vi.mock("@/app/(console)/actions", () => ({ retryDeadLetter: vi.fn() }));

afterEach(cleanup);

const now = "2026-12-10T12:05:00Z";
const crawl: DeadLetter = {
  id: "0193b7a0-0000-7000-8000-000000000001", kind: "Crawl", taskId: "0193b7a0-0000-7000-8000-000000000002",
  crawlJobId: "0193b7a0-0000-7000-8000-000000000003", documentVersionId: null, queryText: null, siteId: "testsite",
  url: "http://testsite:8080/fail", lastError: "gave up after 4 attempts: HTTP 500", attemptCount: 4, deadLetteredAt: "2026-12-10T12:00:00Z",
};
const index: DeadLetter = {
  id: "0193b7a0-0000-7000-8000-000000000004", kind: "Index", taskId: null, crawlJobId: null,
  documentVersionId: "0193b7a0-0000-7000-8000-000000000005", queryText: null, siteId: "jenkins-io", url: "https://www.jenkins.io/doc/",
  lastError: "gave up after 5 attempts: connection refused", attemptCount: 5, deadLetteredAt: "2026-12-10T12:01:00Z",
};

const query: DeadLetter = {
  id: "0193b7a0-0000-7000-8000-000000000006", kind: "Query", taskId: null, crawlJobId: null, documentVersionId: null,
  queryText: "how do I use withCredentials?", siteId: null, url: null,
  lastError: "HttpRequestException: connection refused", attemptCount: 1, deadLetteredAt: "2026-12-10T12:02:00Z",
};

describe("DeadLetterTable", () => {
  it("names the kind of each entry", () => {
    render(<DeadLetterTable items={[crawl, index]} now={now} caption="Dead letters" />);

    const [, crawlRow, indexRow] = screen.getAllByRole("row");
    expect(within(crawlRow!).getByText("Crawl")).toBeDefined();
    expect(within(indexRow!).getByText("Index job")).toBeDefined();
    expect(within(indexRow!).getByText("https://www.jenkins.io/doc/")).toBeDefined();
    expect(within(indexRow!).getByText("5")).toBeDefined();
  });

  it("shows a query job's question, no site and no Retry", () => {
    render(<DeadLetterTable items={[crawl, query]} now={now} caption="Dead letters" />);

    const [, crawlRow, queryRow] = screen.getAllByRole("row");
    expect(within(queryRow!).getByText("Query job")).toBeDefined();
    expect(within(queryRow!).getByText("how do I use withCredentials?")).toBeDefined();
    expect(within(queryRow!).getByText("—")).toBeDefined();
    expect(within(queryRow!).queryByRole("button", { name: "Retry" })).toBeNull();
    expect(within(crawlRow!).getByRole("button", { name: "Retry" })).toBeDefined();
  });
});
