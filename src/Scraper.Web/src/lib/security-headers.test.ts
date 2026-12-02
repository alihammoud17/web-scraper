import { describe, expect, it } from "vitest";
import { buildCsp, newNonce, securityHeaders } from "./security-headers";

describe("buildCsp", () => {
  it("allows scripts only with this request's nonce, and nothing may frame the console", () => {
    const csp = buildCsp("abc123", false);

    expect(csp).toContain("script-src 'self' 'nonce-abc123' 'strict-dynamic'");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).toContain("object-src 'none'");
    expect(csp).toContain("connect-src 'self'");
    expect(csp).not.toContain("unsafe-eval");
    expect(csp).not.toMatch(/script-src[^;]*unsafe-inline/);
  });

  it("adds what the development server needs, only there", () => {
    const csp = buildCsp("n", true);
    expect(csp).toContain("'unsafe-eval'");
    expect(csp).toContain("connect-src 'self' ws:");
  });
});

describe("securityHeaders and newNonce", () => {
  it("sends no referrer, no MIME sniffing, no device permissions", () => {
    expect(securityHeaders("x")).toMatchObject({
      "Content-Security-Policy": "x",
      "Referrer-Policy": "no-referrer",
      "X-Content-Type-Options": "nosniff",
    });
    expect(securityHeaders("x")["Permissions-Policy"]).toContain("camera=()");
  });

  it("makes a different 16-byte nonce each time", () => {
    const a = newNonce();
    expect(atob(a)).toHaveLength(16);
    expect(newNonce()).not.toBe(a);
  });
});
