import { sealData, unsealData } from "iron-session";

/**
 * The session the web server keeps for a signed-in user, sealed (encrypted and authenticated, iron-session) into one
 * httpOnly cookie. It holds the API's JWT; the browser can neither read nor forge it (the BFF, ADR 0017).
 * Pure functions, so they're unit-tested without Next.js.
 */
export const SESSION_COOKIE = "scraper_session";

export type Role = "admin" | "viewer";

export interface SessionData {
  readonly accessToken: string;
  /** When the API token expires (ISO 8601). */
  readonly expiresAt: string;
  readonly username: string;
  readonly role: Role;
}

/**
 * The cookie outlives the token by this much, so a request just after expiry still carries the session and the user
 * sees "your session expired" instead of a bare login page.
 */
export const EXPIRY_GRACE_SECONDS = 300;

export function isRole(value: unknown): value is Role {
  return value === "admin" || value === "viewer";
}

export function isExpired(session: SessionData, now: Date): boolean {
  return Date.parse(session.expiresAt) <= now.getTime();
}

/** Seconds the cookie (and its seal) may live: until the token expires, plus the grace period; at least one minute. */
export function sessionLifetimeSeconds(session: SessionData, now: Date): number {
  const remaining = Math.floor((Date.parse(session.expiresAt) - now.getTime()) / 1000);
  return Math.max(60, remaining + EXPIRY_GRACE_SECONDS);
}

export function sealSession(session: SessionData, secret: string, now: Date): Promise<string> {
  return sealData(session, { password: secret, ttl: sessionLifetimeSeconds(session, now) });
}

/** The session in a cookie value, or null when it was tampered with, sealed with another key, or its seal expired. */
export async function unsealSession(value: string, secret: string): Promise<SessionData | null> {
  try {
    const data = await unsealData<Partial<Record<keyof SessionData, unknown>>>(value, { password: secret });
    const { accessToken, expiresAt, username, role } = data;
    if (
      typeof accessToken !== "string" || accessToken === "" ||
      typeof expiresAt !== "string" || Number.isNaN(Date.parse(expiresAt)) ||
      typeof username !== "string" || username === "" ||
      !isRole(role)
    ) {
      return null;
    }
    return { accessToken, expiresAt, username, role };
  } catch {
    return null;
  }
}

/**
 * The cookie's attributes. httpOnly: no script can read it. Secure: only sent over HTTPS, and to http://localhost,
 * which browsers treat as a secure context (so it works in local Docker). SameSite=Lax: not sent with cross-site POSTs,
 * one of the two CSRF defences for Server Actions (the other is Next.js's Origin check).
 */
export function sessionCookieOptions(session: SessionData, now: Date) {
  return {
    httpOnly: true,
    secure: true,
    sameSite: "lax" as const,
    path: "/",
    maxAge: sessionLifetimeSeconds(session, now),
  };
}
