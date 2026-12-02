import "server-only";
import { serverEnv } from "./env";

/**
 * A missing or weak setting stops the process at startup, not on the first request. Next.js only logs an error thrown
 * from the instrumentation hook and keeps serving, so this exits itself: a misconfigured container must stop (and say
 * why), not sit there answering 500s.
 */
export function checkConfigurationOrExit(): void {
  try {
    serverEnv();
  } catch (error) {
    console.error(error instanceof Error ? error.message : error);
    process.exit(1);
  }
}
