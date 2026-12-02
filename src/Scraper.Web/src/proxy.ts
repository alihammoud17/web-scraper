import { NextResponse, type NextRequest } from "next/server";
import { FORBIDDEN_PATH, routeDecision } from "@/lib/auth/routes";
import { SESSION_COOKIE, unsealSession } from "@/lib/auth/session-data";
import { serverEnv } from "@/lib/server/env";

/**
 * Runs before every page (Next.js 16's proxy, formerly middleware; Node runtime). It unseals the session cookie and
 * applies routeDecision: no session → /login?next=…, expired → /login?expired=1 (cookie deleted), a viewer on an admin
 * page → the 403 view. Layouts check again; the API checks every call.
 */
export async function proxy(request: NextRequest) {
  const cookie = request.cookies.get(SESSION_COOKIE)?.value;
  const session = cookie ? await unsealSession(cookie, serverEnv().SESSION_SECRET) : null;
  const decision = routeDecision(request.nextUrl.pathname, request.nextUrl.search, session, cookie !== undefined, new Date());

  let response: NextResponse;
  switch (decision.kind) {
    case "redirect":
      response = NextResponse.redirect(new URL(decision.to, request.url));
      break;
    case "forbidden":
      return NextResponse.rewrite(new URL(FORBIDDEN_PATH, request.url), { status: 403 });
    case "next":
      response = NextResponse.next();
      break;
  }
  if (decision.clearSession) {
    response.cookies.delete(SESSION_COOKIE);
  }
  return response;
}

export const config = {
  // Everything except Next's own assets and static files.
  matcher: ["/((?!_next/static|_next/image|favicon\\.svg|.*\\.(?:svg|png|jpg|jpeg|gif|webp|ico|css|js|map|txt|woff2?)$).*)"],
};
