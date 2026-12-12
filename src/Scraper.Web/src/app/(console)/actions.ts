"use server";

import { revalidatePath } from "next/cache";
import { redirect } from "next/navigation";
import { LOGIN_PATH, SESSION_EXPIRED_PATH } from "@/lib/auth/routes";
import type { AskResponse } from "@/lib/api/types";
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

/** What the Ask form gets back: the API's answer, or a failure in the same shape as the admin actions. */
export type AskResult =
  | { readonly ok: true; readonly answer: AskResponse }
  | Extract<ActionResult, { ok: false }>;

/**
 * Asks POST /ask (P18a) for any signed-in user. A Server Action, not a GET page: each question is a paid model call,
 * and a URL would ask again on every reload, back button or prefetch. The API checks the length, the rate limit and the
 * daily cost cap.
 */
export async function askQuestion(_previous: AskResult | null, form: FormData): Promise<AskResult> {
  const question = String(form.get("question") ?? "").trim();
  const site = String(form.get("site") ?? "").trim();
  if (question === "") return { ok: false, message: "Type a question first.", fieldErrors: { question: "Type a question." } };

  const session = await getSession();
  if (!session) redirect(LOGIN_PATH);
  try {
    const answer = ok(await apiFor(session.accessToken).POST("/ask", { body: { question, site: site || null } }));
    return { ok: true, answer };
  } catch (error) {
    // The daily budget's 429 says when /ask reopens; the per-minute limiter sends no detail.
    if (error instanceof ApiError && error.status === 429 && error.detail) return { ok: false, message: error.detail };
    // failure() only ever returns ok: false (or throws).
    return failure(error, {
      429: "You've asked too many questions this minute. Wait a minute and ask again.",
      502: "The answer failed. An admin can see the job under Dead letters.",
      504: "No worker answered in time. Try again in a moment.",
    }) as AskResult;
  }
}
