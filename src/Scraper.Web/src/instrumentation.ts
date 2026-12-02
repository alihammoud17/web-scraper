/**
 * Runs once when the server starts. The Node-only check lives in its own module, imported only on the Node runtime
 * (Next.js's documented pattern), because this file is also compiled for the Edge runtime.
 */
export async function register(): Promise<void> {
  if (process.env.NEXT_RUNTIME === "nodejs") {
    const { checkConfigurationOrExit } = await import("@/lib/server/startup");
    checkConfigurationOrExit();
  }
}
