import { NextResponse, type NextRequest } from "next/server";
import { FORBIDDEN_PATH, routeDecision } from "@/lib/auth/routes";
import { SESSION_COOKIE, unsealSession } from "@/lib/auth/session-data";
import { serverEnv } from "@/lib/server/env";
import { buildCsp, newNonce, securityHeaders } from "@/lib/security-headers";

/**
 * Runs before every page (Next.js 16's proxy, formerly middleware; Node runtime).
 * 1. Session: unseals the cookie and applies routeDecision: no session → /login?next=…, expired → /login?expired=1
 *    (cookie deleted), a viewer on an admin page → the 403 view. Layouts check again; the API checks every call.
 * 2. Security headers on every response, with a per-request CSP nonce that Next.js applies to its own scripts (it reads
 *    the policy from the request headers set here).
 */
export async function proxy(request: NextRequest) {
  const cookie = request.cookies.get(SESSION_COOKIE)?.value;
  const session = cookie ? await unsealSession(cookie, serverEnv().SESSION_SECRET) : null;
  const decision = routeDecision(request.nextUrl.pathname, request.nextUrl.search, session, cookie !== undefined, new Date());

  const nonce = newNonce();
  const csp = buildCsp(nonce, process.env.NODE_ENV === "development");
  const requestHeaders = new Headers(request.headers);
  requestHeaders.set("x-nonce", nonce);
  requestHeaders.set("Content-Security-Policy", csp);

  let response: NextResponse;
  switch (decision.kind) {
    case "redirect":
      response = NextResponse.redirect(new URL(decision.to, request.url));
      break;
    case "forbidden":
      response = NextResponse.rewrite(new URL(FORBIDDEN_PATH, request.url), { status: 403, request: { headers: requestHeaders } });
      break;
    case "next":
      response = NextResponse.next({ request: { headers: requestHeaders } });
      break;
  }
  if (decision.kind !== "forbidden" && decision.clearSession) {
    response.cookies.delete(SESSION_COOKIE);
  }
  for (const [name, value] of Object.entries(securityHeaders(csp))) {
    response.headers.set(name, value);
  }
  return response;
}

export const config = {
  // Everything except Next's own assets and static files.
  matcher: ["/((?!_next/static|_next/image|favicon\\.svg|.*\\.(?:svg|png|jpg|jpeg|gif|webp|ico|css|js|map|txt|woff2?)$).*)"],
};
