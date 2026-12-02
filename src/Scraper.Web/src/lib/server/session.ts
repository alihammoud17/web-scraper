import "server-only";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import {
  isExpired,
  SESSION_COOKIE,
  sealSession,
  sessionCookieOptions,
  unsealSession,
  type SessionData,
} from "@/lib/auth/session-data";
import { LOGIN_PATH, SESSION_EXPIRED_PATH } from "@/lib/auth/routes";
import { SessionExpiredError } from "./api-errors";
import { serverEnv } from "./env";

/** The signed-in user's session, or null (none, unreadable, or the token expired). */
export async function getSession(): Promise<SessionData | null> {
  const value = (await cookies()).get(SESSION_COOKIE)?.value;
  if (!value) {
    return null;
  }
  const session = await unsealSession(value, serverEnv().SESSION_SECRET);
  return session && !isExpired(session, new Date()) ? session : null;
}

/** For pages and layouts behind the login: the session, or a redirect to /login. */
export async function requireSession(): Promise<SessionData> {
  const session = await getSession();
  if (!session) {
    redirect(LOGIN_PATH);
  }
  return session;
}

/** Writes the sealed session cookie. Only in a Server Action or route handler (Server Components can't set cookies). */
export async function startSession(session: SessionData): Promise<void> {
  const now = new Date();
  const sealed = await sealSession(session, serverEnv().SESSION_SECRET, now);
  (await cookies()).set(SESSION_COOKIE, sealed, sessionCookieOptions(session, now));
}

export async function endSession(): Promise<void> {
  (await cookies()).delete(SESSION_COOKIE);
}

/**
 * Call from a catch block around API calls in Server Components: an expired or revoked token sends the user through
 * /session-expired, which deletes the cookie (a render can't) and goes on to /login?expired=1. Other errors rethrow.
 */
export function rethrowUnlessExpired(error: unknown): never {
  if (error instanceof SessionExpiredError) {
    redirect(SESSION_EXPIRED_PATH);
  }
  throw error;
}
