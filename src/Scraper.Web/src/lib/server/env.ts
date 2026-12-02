import "server-only";

/** The web server's own settings. Server-only: none of them may reach a client bundle (no NEXT_PUBLIC_ anything). */
export interface ServerEnv {
  /** Where the API listens, seen from the web server (compose: http://api:8080). The browser never calls it. */
  readonly API_BASE_URL: string;
  /** Seals the session cookie (iron-session). At least 32 characters. */
  readonly SESSION_SECRET: string;
}

export const MIN_SECRET_LENGTH = 32;

/** Validates the settings; throws one error that lists every problem, so a misconfigured container fails at startup. */
export function readServerEnv(source: Readonly<Record<string, string | undefined>>): ServerEnv {
  const problems: string[] = [];

  const apiBaseUrl = source.API_BASE_URL?.trim() ?? "";
  if (apiBaseUrl === "") {
    problems.push("API_BASE_URL is not set.");
  } else if (!/^https?:\/\/[^/]+/.test(apiBaseUrl)) {
    problems.push(`API_BASE_URL must be an http(s) URL, got "${apiBaseUrl}".`);
  }

  const secret = source.SESSION_SECRET ?? "";
  if (secret.trim() === "") {
    problems.push("SESSION_SECRET is not set.");
  } else if (secret.length < MIN_SECRET_LENGTH) {
    problems.push(`SESSION_SECRET is ${secret.length} characters; use at least ${MIN_SECRET_LENGTH} random characters.`);
  }

  if (problems.length > 0) {
    throw new Error(`Web UI configuration: ${problems.join(" ")}`);
  }
  return { API_BASE_URL: apiBaseUrl.replace(/\/+$/, ""), SESSION_SECRET: secret };
}

let cached: ServerEnv | undefined;

/** The validated settings from process.env, read once. */
export function serverEnv(): ServerEnv {
  cached ??= readServerEnv(process.env);
  return cached;
}
