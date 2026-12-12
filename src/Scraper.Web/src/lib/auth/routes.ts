import { isExpired, type Role, type SessionData } from "./session-data";

/**
 * Which routes need what, as pure functions: proxy.ts applies them on every request, and the unit tests pin them.
 * The proxy is the optimistic first line; layouts check the session again (requireSession, the admin layout), and the
 * API enforces roles on every call regardless.
 */
export const LOGIN_PATH = "/login";
export const FORBIDDEN_PATH = "/forbidden";
export const SESSION_EXPIRED_PATH = "/session-expired";

/** Reachable without a session. /bff/* route handlers check the session themselves and answer 401. */
const PUBLIC_PREFIXES = [LOGIN_PATH, FORBIDDEN_PATH, SESSION_EXPIRED_PATH, "/bff/"];

/** Admin-only pages: crawl control and the dead-letter queue. */
const ADMIN_PREFIXES = ["/crawls", "/dlq"];

const startsWithSegment = (path: string, prefix: string) =>
  prefix.endsWith("/") ? path.startsWith(prefix) : path === prefix || path.startsWith(`${prefix}/`);

export const isPublicPath = (path: string) => PUBLIC_PREFIXES.some((p) => startsWithSegment(path, p));
export const isAdminPath = (path: string) => ADMIN_PREFIXES.some((p) => startsWithSegment(path, p));

export type RouteDecision =
  | { readonly kind: "next"; readonly clearSession: boolean }
  | { readonly kind: "redirect"; readonly to: string; readonly clearSession: boolean }
  | { readonly kind: "forbidden" };

/**
 * @param session the unsealed session, or null (no cookie, or one that didn't unseal)
 * @param hadCookie a cookie was sent, so an unusable one should be deleted
 */
export function routeDecision(path: string, search: string, session: SessionData | null, hadCookie: boolean, now: Date): RouteDecision {
  const expired = session !== null && isExpired(session, now);
  const usable = session !== null && !expired;
  const clearSession = hadCookie && !usable;

  if (isPublicPath(path)) {
    if (usable && path === LOGIN_PATH) {
      return { kind: "redirect", to: "/", clearSession: false };
    }
    return { kind: "next", clearSession };
  }
  if (expired) {
    return { kind: "redirect", to: `${LOGIN_PATH}?expired=1`, clearSession: true };
  }
  if (!usable) {
    return { kind: "redirect", to: `${LOGIN_PATH}?next=${encodeURIComponent(path + search)}`, clearSession };
  }
  if (isAdminPath(path) && session.role !== "admin") {
    return { kind: "forbidden" };
  }
  return { kind: "next", clearSession: false };
}

/** Where to go after login: only a path on this site (no "//evil.com", no "https://…", no backslash tricks). */
export function safeNext(next: string | null | undefined): string {
  if (!next || !next.startsWith("/") || next.startsWith("//") || next.includes("\\") || /[\u0000-\u001f]/.test(next)) {
    return "/";
  }
  if (next === LOGIN_PATH || next.startsWith(`${LOGIN_PATH}?`)) {
    return "/";
  }
  return next;
}

export interface NavItem {
  readonly href: "/" | "/search" | "/ask" | "/documents" | "/crawls" | "/dlq";
  readonly label: string;
  readonly adminOnly: boolean;
}

const NAV: readonly NavItem[] = [
  { href: "/", label: "Dashboard", adminOnly: false },
  { href: "/search", label: "Search", adminOnly: false },
  { href: "/ask", label: "Ask", adminOnly: false },
  { href: "/documents", label: "Documents", adminOnly: false },
  { href: "/crawls", label: "Crawls", adminOnly: true },
  { href: "/dlq", label: "Dead letters", adminOnly: true },
];

/** The sidebar for a role: viewers don't see admin pages (the proxy and the API refuse them anyway). */
export function navFor(role: Role): readonly NavItem[] {
  return NAV.filter((item) => role === "admin" || !item.adminOnly);
}
