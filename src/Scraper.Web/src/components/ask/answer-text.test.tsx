// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { AskCitation } from "@/lib/api/types";
import { AnswerText } from "./answer-text";

afterEach(cleanup);

const citation = (number: number, url: string): AskCitation => ({
  number,
  documentId: `0193a0b1-0000-7000-8000-00000000000${number}`,
  siteId: "jenkins-io",
  url,
  title: `Source title ${number}`,
  headingPath: [],
  snippet: "",
  licence: "CC-BY-SA-4.0",
});

describe("AnswerText", () => {
  it("links each citation number to that citation's source URL, in a new tab", () => {
    render(<AnswerText answer="Bind them with `withCredentials` [2]." citations={[citation(2, "https://www.jenkins.io/doc/creds/")]} />);

    const link = screen.getByRole("link", { name: "Source 2: Source title 2" });
    expect(link.getAttribute("href")).toBe("https://www.jenkins.io/doc/creds/");
    expect(link.getAttribute("target")).toBe("_blank");
    expect(link.getAttribute("rel")).toBe("noopener noreferrer");
    expect(link.textContent).toBe("[2]");
    expect(screen.getByText("withCredentials").tagName).toBe("CODE");
  });

  it("leaves a number without a citation, or with a non-http URL, as plain text", () => {
    const { container } = render(<AnswerText answer="One [1]. Two [2]." citations={[citation(2, "javascript:alert(1)")]} />);

    expect(container.querySelectorAll("a")).toHaveLength(0);
    expect(container.textContent).toBe("One [1]. Two [2].");
  });

  it("shows markup and markdown links in the answer as text, never as elements or links", () => {
    const answer = 'See <script>alert(1)</script> and <img src=x onerror="alert(2)"> or [x](javascript:alert(3)) [1].';
    const { container } = render(<AnswerText answer={answer} citations={[citation(1, "https://www.jenkins.io/")]} />);

    expect(container.querySelector("script, img")).toBeNull();
    expect(container.textContent).toContain("<script>alert(1)</script>");
    expect(container.textContent).toContain("[x](javascript:alert(3))");
    expect([...container.querySelectorAll("a")].map((a) => a.getAttribute("href"))).toEqual(["https://www.jenkins.io/"]);
  });

  it("renders a fenced block as preformatted code", () => {
    const { container } = render(<AnswerText answer={"Like this [1]:\n```\nsh 'mvn -B verify'\n```"} citations={[]} />);

    expect(container.querySelector("pre code")?.textContent).toBe("sh 'mvn -B verify'");
  });
});
