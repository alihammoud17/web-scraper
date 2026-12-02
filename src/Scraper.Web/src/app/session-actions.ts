"use server";

import { redirect } from "next/navigation";
import { LOGIN_PATH } from "@/lib/auth/routes";
import { endSession } from "@/lib/server/session";

/** Deletes the session cookie (POST from a form button, never a GET link). The API token simply expires. */
export async function logout(): Promise<void> {
  await endSession();
  redirect(LOGIN_PATH);
}
