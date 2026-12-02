"use server";

import { redirect } from "next/navigation";
import { safeNext } from "@/lib/auth/routes";
import { isRole } from "@/lib/auth/session-data";
import { apiFor, ok } from "@/lib/server/api";
import { ApiError, SessionExpiredError } from "@/lib/server/api-errors";
import { startSession } from "@/lib/server/session";

export interface LoginState {
  readonly error?: string;
  readonly fieldErrors?: { readonly username?: string; readonly password?: string };
  /** Echoed back so the form keeps it after an error (never the password). */
  readonly username?: string;
}

const MAX_USERNAME = 64;
const MAX_PASSWORD = 256;

/**
 * Exchanges a username and password for the API's token, server-side, and keeps the token in the sealed session
 * cookie. Server Actions are POST-only and Next.js rejects them when the Origin header doesn't match the host (CSRF).
 */
export async function login(_previous: LoginState, form: FormData): Promise<LoginState> {
  const username = String(form.get("username") ?? "").trim();
  const password = String(form.get("password") ?? "");
  const fieldErrors: { username?: string; password?: string } = {};
  if (username === "") fieldErrors.username = "Enter your username.";
  else if (username.length > MAX_USERNAME) fieldErrors.username = `At most ${MAX_USERNAME} characters.`;
  if (password === "") fieldErrors.password = "Enter your password.";
  else if (password.length > MAX_PASSWORD) fieldErrors.password = `At most ${MAX_PASSWORD} characters.`;
  if (Object.keys(fieldErrors).length > 0) {
    return { fieldErrors, username };
  }

  try {
    const token = ok(await apiFor().POST("/auth/token", { body: { username, password } }));
    if (!isRole(token.role)) {
      return { error: `The API returned an unknown role "${token.role}".`, username };
    }
    await startSession({ accessToken: token.accessToken, expiresAt: token.expiresAt, username, role: token.role });
  } catch (error) {
    if (error instanceof SessionExpiredError) {
      // A 401 from /auth/token means wrong credentials; the API gives the same answer for an unknown user.
      return { error: "Invalid username or password.", username };
    }
    if (error instanceof ApiError) {
      return {
        error: error.status === 400 ? "Check the highlighted fields." : error.message,
        fieldErrors: {
          ...(error.fieldErrors.username?.[0] ? { username: error.fieldErrors.username[0] } : {}),
          ...(error.fieldErrors.password?.[0] ? { password: error.fieldErrors.password[0] } : {}),
        },
        username,
      };
    }
    if (error instanceof TypeError) {
      // fetch() throws a TypeError when the API can't be reached at all.
      return { error: "The API isn't reachable right now. Try again in a moment.", username };
    }
    throw error;
  }
  redirect(safeNext(String(form.get("next") ?? "")) as never);
}
