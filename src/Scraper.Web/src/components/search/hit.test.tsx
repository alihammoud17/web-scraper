// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { Hit } from "./hit";

afterEach(cleanup);

const hit = {
  documentId: "0193a0b1-0000-7000-8000-000000000001",
  siteId: "jenkins-io",
  url: "https://www.jenkins.io/doc/book/pipeline/jenkinsfile/",
  title: "Using a Jenkinsfile",
  kind: "Documentation",
  rank: 0.4,
  snippet: 'Bind them with <mark>withCredentials</mark> <script>alert("x")</script> in a step.',
  changedAt: "2026-12-02T10:00:00Z",
};

describe("Hit", () => {
  it("links the title to the document and names the site by its display name", () => {
    render(<Hit hit={hit} siteName="jenkins.io" now="2026-12-02T10:05:00Z" />);

    expect(screen.getByRole("link", { name: "Using a Jenkinsfile" }).getAttribute("href")).toBe(`/documents/${hit.documentId}`);
    expect(screen.getByText("jenkins.io")).toBeTruthy();
    expect(screen.getByText("Documentation")).toBeTruthy();
    expect(screen.getByText("5 min ago")).toBeTruthy();
  });

  it("highlights the matches and shows any other markup as text", () => {
    const { container } = render(<Hit hit={hit} siteName="jenkins.io" now="2026-12-02T10:05:00Z" />);

    expect(container.querySelector("mark")?.textContent).toBe("withCredentials");
    expect(container.querySelector("script")).toBeNull();
    expect(container.textContent).toContain('<script>alert("x")</script>');
  });
});
