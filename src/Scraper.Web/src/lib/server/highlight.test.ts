import { isValidElement, type ReactElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { highlight } from "./highlight";

describe("highlight", () => {
  it("colours a Jenkinsfile as Groovy, with light and dark colours as CSS variables", async () => {
    const node = await highlight("pipeline {\n  agent any\n  stages { stage('Build') { steps { sh 'mvn -B verify' } } }\n}", "jenkinsfile");

    expect(isValidElement(node)).toBe(true);
    const html = renderToStaticMarkup(node as ReactElement);
    expect(html).toContain('class="shiki');
    expect(html).toMatch(/--shiki-light:#[0-9A-Fa-f]{3,8}/);
    expect(html).toMatch(/--shiki-dark:#[0-9A-Fa-f]{3,8}/);
  });

  it("highlights YAML (Tekton) and keeps markup inside code as text", async () => {
    const html = renderToStaticMarkup((await highlight('kind: Task\nmetadata:\n  name: "<script>alert(1)</script>"', "yaml")) as ReactElement);

    expect(html).toContain("&lt;script&gt;");
    expect(html).not.toContain("<script>");
  });

  it("returns null for a language it doesn't highlight", async () => {
    expect(await highlight("IDENTIFICATION DIVISION.", "cobol")).toBeNull();
  });
});
