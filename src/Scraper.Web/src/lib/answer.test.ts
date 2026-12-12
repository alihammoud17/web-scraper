import { describe, expect, it } from "vitest";
import { parseAnswer, sourceHref } from "./answer";

describe("parseAnswer", () => {
  it("turns [n], [1][3] and [1, 3] into citations and keeps [2024] as text", () => {
    expect(parseAnswer("Bind them [2]. Both say so [1][3]. Or [1, 3]. Since [2024].")).toEqual([
      {
        kind: "paragraph",
        parts: [
          { text: "Bind them " }, { cite: [2] }, { text: ". Both say so " }, { cite: [1] }, { cite: [3] },
          { text: ". Or " }, { cite: [1, 3] }, { text: ". Since [2024]." },
        ],
      },
    ]);
  });

  it("splits lines into paragraphs and keeps inline code, citations inside it included, as code", () => {
    expect(parseAnswer("Use `withCredentials` [1].\n\nNot `a[1]` here.")).toEqual([
      { kind: "paragraph", parts: [{ text: "Use " }, { code: "withCredentials" }, { text: " " }, { cite: [1] }, { text: "." }] },
      { kind: "paragraph", parts: [{ text: "Not " }, { code: "a[1]" }, { text: " here." }] },
    ]);
  });

  it("keeps a fenced code block as one block, without its language line", () => {
    expect(parseAnswer("Like this [1]:\n```groovy\nsteps {\n  sh 'mvn -B verify'\n}\n```\nDone [1].")).toEqual([
      { kind: "paragraph", parts: [{ text: "Like this " }, { cite: [1] }, { text: ":" }] },
      { kind: "code", code: "steps {\n  sh 'mvn -B verify'\n}" },
      { kind: "paragraph", parts: [{ text: "Done " }, { cite: [1] }, { text: "." }] },
    ]);
  });

  it("returns no blocks for an empty answer", () => {
    expect(parseAnswer("")).toEqual([]);
  });
});

describe("sourceHref", () => {
  it("accepts absolute http and https URLs", () => {
    expect(sourceHref("https://www.jenkins.io/doc/book/")).toBe("https://www.jenkins.io/doc/book/");
    expect(sourceHref("http://testsite-versions:8080/editable/a")).toBe("http://testsite-versions:8080/editable/a");
  });

  it.each(["javascript:alert(1)", " JavaScript:alert(1)", "data:text/html,<script>x</script>", "/documents/1", "not a url", ""])(
    "gives no link for %j",
    (url) => expect(sourceHref(url)).toBeNull(),
  );
});
