// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { AskCitation } from "@/lib/api/types";
import { Sources } from "./sources";

afterEach(cleanup);

const citations: AskCitation[] = [
  {
    number: 1,
    documentId: "0193a0b1-0000-7000-8000-000000000001",
    siteId: "jenkins-io",
    url: "https://www.jenkins.io/doc/book/using/using-credentials/",
    title: "Using credentials",
    headingPath: ["Pipeline", "Handling credentials"],
    snippet: 'Bind them with <mark>withCredentials</mark> <script>alert("x")</script>.',
    licence: "CC-BY-SA-4.0",
  },
  {
    number: 3,
    documentId: "0193a0b1-0000-7000-8000-000000000003",
    siteId: "artifacthub",
    url: "javascript:alert(1)",
    title: "git-clone",
    headingPath: [],
    snippet: "",
    licence: "Apache-2.0",
  },
];

describe("Sources", () => {
  it("numbers the sources as cited and links each title to its API URL in a new tab", () => {
    render(<Sources citations={citations} siteName={(id) => (id === "jenkins-io" ? "jenkins.io" : id)} />);

    const items = screen.getAllByRole("listitem");
    expect(items.map((li) => li.textContent?.slice(0, 3))).toEqual(["[1]", "[3]"]);
    const link = screen.getByRole("link", { name: "Using credentials" });
    expect(link.getAttribute("href")).toBe("https://www.jenkins.io/doc/book/using/using-credentials/");
    expect(link.getAttribute("rel")).toBe("noopener noreferrer");
    expect(screen.getByText("jenkins.io")).toBeTruthy();
    expect(screen.getByText("Pipeline › Handling credentials")).toBeTruthy();
    expect(screen.getByText("Licence: CC-BY-SA-4.0")).toBeTruthy();
  });

  it("gives a non-http URL no link, keeps <mark> in the snippet and shows other markup as text", () => {
    const { container } = render(<Sources citations={citations} siteName={(id) => id} />);

    expect(screen.queryByRole("link", { name: "git-clone" })).toBeNull();
    expect(container.querySelector("mark")?.textContent).toBe("withCredentials");
    expect(container.querySelector("script")).toBeNull();
    expect(container.textContent).toContain('<script>alert("x")</script>');
  });
});
