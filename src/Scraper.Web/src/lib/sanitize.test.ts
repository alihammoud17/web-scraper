import { describe, expect, it } from "vitest";
import { sanitizeSnippet } from "./sanitize";

describe("sanitizeSnippet", () => {
  it("keeps the API's highlight marks and its encoded text as is", () => {
    expect(sanitizeSnippet("Use <mark>withCredentials</mark> &amp; a &lt;b&gt; tag")).toBe("Use <mark>withCredentials</mark> &amp; a &lt;b&gt; tag");
  });

  it("escapes any other tag to visible text", () => {
    expect(sanitizeSnippet('x <script>alert(1)</script> y')).toBe("x &lt;script&gt;alert(1)&lt;/script&gt; y");
    // An escaped tag also loses its attributes: nothing of the handler survives, not even as text.
    expect(sanitizeSnippet('<img src=x onerror="alert(1)">')).toBe("&lt;img /&gt;");
  });

  it("strips attributes from <mark>", () => {
    expect(sanitizeSnippet('<mark onclick="steal()" class="x">hit</mark>')).toBe("<mark>hit</mark>");
  });

  it("never lets a link through", () => {
    expect(sanitizeSnippet('<a href="javascript:alert(1)">click</a>')).not.toContain("<a");
  });
});
