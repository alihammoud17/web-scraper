/**
 * Runs once when the server starts: a missing or weak setting stops the process here, not on the first request.
 * Next.js only logs an error thrown from this hook and keeps the process alive, so the hook exits itself: a container
 * with a bad configuration must stop (and show why), not sit there answering 500s.
 */
export async function register(): Promise<void> {
  if (process.env.NEXT_RUNTIME !== "nodejs") {
    return;
  }
  const { serverEnv } = await import("@/lib/server/env");
  try {
    serverEnv();
  } catch (error) {
    console.error(error instanceof Error ? error.message : error);
    process.exit(1);
  }
}
