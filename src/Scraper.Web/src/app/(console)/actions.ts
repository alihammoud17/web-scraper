"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import { LOGIN_PATH, SESSION_EXPIRED_PATH } from "@/lib/auth/routes";
import { apiFor, ok, type ApiClient } from "@/lib/server/api";
import { ApiError, SessionExpiredError } from "@/lib/server/api-errors";
import { isUuid } from "@/lib/server/crawls";
import { getSession } from "@/lib/server/session";

/** What an admin action reports back to the form or button that ran it. */
export type ActionResult =
  | { readonly ok: true; readonly message: string; readonly href?: string }
  | { readonly ok: false; readonly message: string; readonly fieldErrors?: Readonly<Record<string, string>> };

/**
 * Admin actions check the role here too (a Server Action can be posted to directly), and the API checks it again.
 * Server Actions are POST-only and Next.js refuses them from another origin (CSRF).
 */
async function adminApi(): Promise<ApiClient | ActionResult> {
  const session = await getSession();
  if (!session) redirect(LOGIN_PATH);
  if (session.role !== "admin") return { ok: false, message: "Only admins can do this." };
  return apiFor(session.accessToken);
}

function failure(error: unknown, messages: Partial<Record<number, string>>): ActionResult {
  if (error instanceof SessionExpiredError) redirect(SESSION_EXPIRED_PATH);
  if (error instanceof ApiError) {
    const fieldErrors = Object.fromEntries(Object.entries(error.fieldErrors).map(([field, list]) => [field, list[0] ?? ""]));
    return { ok: false, message: messages[error.status] ?? error.message, ...(Object.keys(fieldErrors).length ? { fieldErrors } : {}) };
  }
  if (error instanceof TypeError) return { ok: false, message: "The API isn't reachable right now. Try again in a moment." };
  throw error;
}

export async function startCrawl(_previous: ActionResult | null, form: FormData): Promise<ActionResult> {
  const siteId = String(form.get("siteId") ?? "").trim();
  const mode = String(form.get("mode") ?? "Full");
  if (siteId === "") return { ok: false, message: "Choose a site to crawl.", fieldErrors: { siteId: "Choose a site." } };
  if (mode !== "Full" && mode !== "Incremental") return { ok: false, message: "Choose Full or Incremental.", fieldErrors: { mode: "Choose a mode." } };

  const api = await adminApi();
  if (!("GET" in api)) return api;
  try {
    const started = ok(await api.POST("/crawls", { body: { siteId, mode } }));
    revalidatePath("/");
    revalidatePath("/crawls");
    return {
      ok: true,
      message: `Started ${mode === "Full" ? "a full" : "an incremental"} crawl of ${siteId} with ${started.seedCount} ${started.seedCount === 1 ? "seed" : "seeds"}.`,
      href: `/crawls/${started.jobId}`,
    };
  } catch (error) {
    return failure(error, { 404: `There is no site "${siteId}".`, 503: "The crawl was stored but its seeds couldn't be queued; it is marked failed. Check RabbitMQ." });
  }
}

export async function cancelCrawl(id: string): Promise<ActionResult> {
  if (!isUuid(id)) return { ok: false, message: "That isn't a crawl id." };
  const api = await adminApi();
  if (!("GET" in api)) return api;
  try {
    ok(await api.POST("/crawls/{id}/cancel", { params: { path: { id } } }));
    revalidatePath("/");
    revalidatePath("/crawls");
    revalidatePath(`/crawls/${id}`);
    return { ok: true, message: "Crawl stopped. Its remaining tasks are skipped without a request." };
  } catch (error) {
    return failure(error, { 404: "That crawl no longer exists." });
  }
}

export async function retryDeadLetter(id: string): Promise<ActionResult> {
  if (!isUuid(id)) return { ok: false, message: "That isn't a dead-letter id." };
  const api = await adminApi();
  if (!("GET" in api)) return api;
  try {
    await api.POST("/dlq/{id}/retry", { params: { path: { id } } });
    revalidatePath("/");
    revalidatePath("/dlq");
    return { ok: true, message: "Requeued from attempt 1. Its crawl is running again." };
  } catch (error) {
    return failure(error, { 404: "That dead letter is gone (already retried and finished?)." });
  }
}
