import { sealData } from "iron-session";
import { describe, expect, it } from "vitest";
import {
  EXPIRY_GRACE_SECONDS,
  isExpired,
  sealSession,
  sessionCookieOptions,
  sessionLifetimeSeconds,
  unsealSession,
  type SessionData,
} from "./session-data";

const secret = "a-test-secret-that-is-at-least-32-characters-long";
const now = new Date("2026-12-02T10:00:00Z");
const session: SessionData = { accessToken: "eyJ.test.token", expiresAt: "2026-12-02T11:00:00Z", username: "admin", role: "admin" };

describe("session sealing", () => {
  it("round-trips through the sealed cookie value, which doesn't show the token", async () => {
    const sealed = await sealSession(session, secret, now);

    expect(sealed).not.toContain("eyJ");
    expect(sealed).not.toContain("admin");
    expect(await unsealSession(sealed, secret)).toEqual(session);
  });

  it("refuses a tampered value or one sealed with another key", async () => {
    const sealed = await sealSession(session, secret, now);
    const tampered = sealed.slice(0, -4) + (sealed.endsWith("AAAA") ? "BBBB" : "AAAA");

    expect(await unsealSession(tampered, secret)).toBeNull();
    expect(await unsealSession(sealed, "another-secret-that-is-at-least-32-characters")).toBeNull();
    expect(await unsealSession("not-a-seal", secret)).toBeNull();
  });

  it("refuses a sealed value that isn't a complete session", async () => {
    const partial = await sealData({ accessToken: "t", username: "x" }, { password: secret });
    const badRole = await sealData({ ...session, role: "root" }, { password: secret });

    expect(await unsealSession(partial, secret)).toBeNull();
    expect(await unsealSession(badRole, secret)).toBeNull();
  });
});

describe("expiry and cookie attributes", () => {
  it("knows when the token expired", () => {
    expect(isExpired(session, now)).toBe(false);
    expect(isExpired(session, new Date("2026-12-02T11:00:00Z"))).toBe(true);
  });

  it("keeps the cookie until the token expires plus the grace period", () => {
    expect(sessionLifetimeSeconds(session, now)).toBe(3600 + EXPIRY_GRACE_SECONDS);
    expect(sessionLifetimeSeconds(session, new Date("2026-12-03T00:00:00Z"))).toBe(60); // never below a minute
  });

  it("sets httpOnly, Secure, SameSite=Lax on the whole site", () => {
    expect(sessionCookieOptions(session, now)).toEqual({
      httpOnly: true,
      secure: true,
      sameSite: "lax",
      path: "/",
      maxAge: 3600 + EXPIRY_GRACE_SECONDS,
    });
  });
});
