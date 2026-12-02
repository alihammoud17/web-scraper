import { readFileSync } from "node:fs";
import { resolve } from "node:path";

/** The repository's .env (passwords and the session secret), read the same way the containers get them. */
export function repoEnv(): Record<string, string> {
  const text = readFileSync(resolve(__dirname, "../../../.env"), "utf8");
  return Object.fromEntries(
    text.split("\n").filter((l) => l.includes("=") && !l.trimStart().startsWith("#")).map((l) => [l.slice(0, l.indexOf("=")), l.slice(l.indexOf("=") + 1)]),
  );
}

export const API = process.env.E2E_API_URL ?? "http://localhost:8080";
export const TESTSITE = process.env.E2E_TESTSITE_URL ?? "http://localhost:8090";
export const STATE_FILE = resolve(__dirname, ".state.json");

export interface E2eState {
  readonly word: string;
  readonly scriptWord: string;
  readonly pagerWord: string;
  readonly versionedDocId: string;
  readonly richDocId: string;
  readonly removedDocId: string;
}
