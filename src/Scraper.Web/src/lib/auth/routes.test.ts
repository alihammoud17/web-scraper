import { describe, expect, it } from "vitest";
import { navFor, routeDecision, safeNext } from "./routes";
import type { SessionData } from "./session-data";

const now = new Date("2026-12-02T10:00:00Z");
const admin: SessionData = { accessToken: "t", expiresAt: "2026-12-02T11:00:00Z", username: "admin", role: "admin" };
const viewer: SessionData = { ...admin, username: "viewer", role: "viewer" };
const expired: SessionData = { ...admin, expiresAt: "2026-12-02T09:00:00Z" };

describe("routeDecision", () => {
  it("sends an anonymous user to the login page, remembering where they were going", () => {
    expect(routeDecision("/documents/42", "?tab=versions", null, false, now)).toEqual({
      kind: "redirect",
      to: "/login?next=%2Fdocuments%2F42%3Ftab%3Dversions",
      clearSession: false,
    });
  });

  it("deletes a cookie that didn't unseal while redirecting", () => {
    expect(routeDecision("/", "", null, true, now)).toEqual({ kind: "redirect", to: "/login?next=%2F", clearSession: true });
  });

  it("sends an expired session to /login?expired=1 and deletes the cookie", () => {
    expect(routeDecision("/search", "", expired, true, now)).toEqual({ kind: "redirect", to: "/login?expired=1", clearSession: true });
  });

  it("lets public pages through, and deletes an expired cookie there too", () => {
    expect(routeDecision("/login", "", null, false, now)).toEqual({ kind: "next", clearSession: false });
    expect(routeDecision("/login", "?expired=1", expired, true, now)).toEqual({ kind: "next", clearSession: true });
    expect(routeDecision("/forbidden", "", null, false, now)).toEqual({ kind: "next", clearSession: false });
    expect(routeDecision("/session-expired", "", expired, true, now)).toEqual({ kind: "next", clearSession: true });
    expect(routeDecision("/bff/dashboard", "", null, false, now)).toEqual({ kind: "next", clearSession: false });
  });

  it("sends a signed-in user away from the login page", () => {
    expect(routeDecision("/login", "", viewer, true, now)).toEqual({ kind: "redirect", to: "/", clearSession: false });
  });

  it("refuses admin pages to a viewer and allows them to an admin", () => {
    for (const path of ["/crawls", "/crawls/01a2", "/dlq"]) {
      expect(routeDecision(path, "", viewer, true, now)).toEqual({ kind: "forbidden" });
      expect(routeDecision(path, "", admin, true, now)).toEqual({ kind: "next", clearSession: false });
    }
  });

  it("matches admin paths by segment, not by prefix text", () => {
    expect(routeDecision("/crawlspace", "", viewer, true, now)).toEqual({ kind: "next", clearSession: false });
    expect(routeDecision("/dlqx", "", viewer, true, now)).toEqual({ kind: "next", clearSession: false });
  });

  it("lets viewers use the console pages", () => {
    for (const path of ["/", "/search", "/documents", "/documents/1/compare"]) {
      expect(routeDecision(path, "", viewer, true, now)).toEqual({ kind: "next", clearSession: false });
    }
  });
});

describe("safeNext", () => {
  it.each([
    ["/documents/42?tab=versions", "/documents/42?tab=versions"],
    [undefined, "/"],
    ["", "/"],
    ["documents", "/"],
    ["//evil.example/phish", "/"],
    ["https://evil.example", "/"],
    ["/\\evil.example", "/"],
    ["/login?next=/x", "/"],
    ["/ok\nSet-Cookie:x", "/"],
  ])("%s → %s", (input, expected) => {
    expect(safeNext(input)).toBe(expected);
  });
});

describe("navFor", () => {
  it("gives admins every section and viewers only the read-only ones", () => {
    expect(navFor("admin").map((i) => i.href)).toEqual(["/", "/search", "/ask", "/documents", "/crawls", "/dlq"]);
    expect(navFor("viewer").map((i) => i.href)).toEqual(["/", "/search", "/ask", "/documents"]);
  });
});
