import "server-only";
import createClient, { type Middleware } from "openapi-fetch";
import type { paths } from "@/lib/api/schema";
import { ApiError, readProblem, SessionExpiredError } from "./api-errors";
import { serverEnv } from "./env";

/**
 * The typed API client (types generated from src/Scraper.Api/openapi.json by `pnpm gen:api`). Server-only: the token
 * travels from the session cookie to the API inside the web server, never to the browser (the BFF, ADR 0017).
 *
 * Every call either returns data or throws: 401 → SessionExpiredError, any other non-2xx → ApiError.
 */
export type ApiClient = ReturnType<typeof createClient<paths>>;

export interface ApiClientOptions {
  readonly baseUrl: string;
  readonly accessToken?: string | undefined;
  /** For tests; defaults to the global fetch. */
  readonly fetch?: typeof fetch;
}

const throwOnError: Middleware = {
  async onResponse({ response }) {
    if (response.ok) {
      return undefined;
    }
    if (response.status === 401) {
      throw new SessionExpiredError();
    }
    throw new ApiError(response.status, await readProblem(response.clone()));
  },
};

export function createApiClient(options: ApiClientOptions): ApiClient {
  const client = createClient<paths>({
    baseUrl: options.baseUrl,
    ...(options.fetch ? { fetch: options.fetch } : {}),
    headers: options.accessToken ? { Authorization: `Bearer ${options.accessToken}` } : {},
    // Always fresh: this is live crawl state, and every request carries a user's token.
    cache: "no-store",
  });
  client.use(throwOnError);
  return client;
}

/** A client for one request: anonymous (login, health) or with the signed-in user's token. */
export function apiFor(accessToken?: string): ApiClient {
  return createApiClient({ baseUrl: serverEnv().API_BASE_URL, accessToken });
}

/** The data of a call that didn't throw (the middleware turns every error into an exception). */
export function ok<T>(result: { data?: T | undefined; error?: unknown }): Exclude<T, undefined> {
  if (result.data === undefined) {
    throw new ApiError(500, { title: "Empty response", detail: "The API returned no body." });
  }
  return result.data as Exclude<T, undefined>;
}
