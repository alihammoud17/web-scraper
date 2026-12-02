import { NextResponse } from "next/server";
import { SESSION_COOKIE } from "@/lib/auth/session-data";

/**
 * Where a page goes when the API answered 401 mid-render: a Server Component can't delete cookies, this route can.
 * Its only effect is a logout, so a cross-site GET to it does no harm.
 *
 * The Location is relative on purpose: inside the standalone server, request.url carries the bind address
 * (http://0.0.0.0:8080), not the host the browser used; a relative Location (RFC 9110) resolves against the latter.
 */
export function GET() {
  const response = new NextResponse(null, { status: 303, headers: { Location: "/login?expired=1" } });
  response.cookies.delete(SESSION_COOKIE);
  return response;
}
