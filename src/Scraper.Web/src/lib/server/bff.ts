import "server-only";
import { NextResponse } from "next/server";
import type { SessionData } from "@/lib/auth/session-data";
import { ApiError, SessionExpiredError } from "./api-errors";
import { getSession } from "./session";

/**
 * The polling routes' shared shape: no session or an expired token → 401 (the browser then goes through
 * /session-expired), an API 404 → 404, anything else → the data, never cached. GET only: they change nothing.
 */
export async function bffJson<T>(load: (session: SessionData) => Promise<T>): Promise<NextResponse> {
  const session = await getSession();
  if (!session) {
    return NextResponse.json({ error: "Not signed in." }, { status: 401 });
  }
  try {
    return NextResponse.json(await load(session), { headers: { "Cache-Control": "no-store" } });
  } catch (error) {
    if (error instanceof SessionExpiredError) {
      return NextResponse.json({ error: "Session expired." }, { status: 401 });
    }
    if (error instanceof ApiError && error.status === 404) {
      return NextResponse.json({ error: error.message }, { status: 404 });
    }
    throw error;
  }
}
